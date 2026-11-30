using FluentValidation;
using Microsoft.AspNetCore.Identity;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Application.Access;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Users;

public sealed record CreateUserCommand(
    string UserName,
    string FullName,
    string? Email,
    string? PhoneNumber,
    string TemporaryPassword,
    IReadOnlyList<string> Roles,
    ScopeLevel? ScopeLevel,
    Guid? BranchId,
    Guid? TeamId,
    Guid? WarehouseId,
    Guid? SalespersonId = null) : ICommand<Guid>;

internal sealed class CreateUserValidator : AbstractValidator<CreateUserCommand>
{
    public CreateUserValidator()
    {
        RuleFor(c => c.UserName).NotEmpty().WithMessage("اسم المستخدم مطلوب.").MaximumLength(64)
            .Matches("^[a-zA-Z0-9._-]+$").WithMessage("اسم المستخدم يقبل الحروف اللاتينية والأرقام و . _ - فقط.");
        // اسم المندوب من الـ ERP؛ غيره يُكتب
        RuleFor(c => c.FullName).NotEmpty().When(c => c.SalespersonId is null).WithMessage("الاسم الكامل مطلوب.").MaximumLength(150);
        RuleFor(c => c.Email).EmailAddress().When(c => !string.IsNullOrWhiteSpace(c.Email)).WithMessage("البريد الإلكتروني غير صحيح.");
        RuleFor(c => c.PhoneNumber).MaximumLength(30);
        RuleFor(c => c.TemporaryPassword).NotEmpty().MinimumLength(10).WithMessage("كلمة المرور المؤقتة لا تقل عن 10 أحرف.");
        RuleFor(c => c.Roles).NotEmpty().WithMessage("يجب اختيار دور واحد على الأقل.");
        RuleForEach(c => c.Roles).Must(r => Roles.ArabicNames.ContainsKey(r)).WithMessage("دور غير معروف: {PropertyValue}.");
    }
}

internal sealed class CreateUserHandler(
    UserManager<AppUser> userManager,
    IIdentityDbContext db,
    EffectivePermissions effectivePermissions,
    AccessRules rules,
    ICurrentUser currentUser) : ICommandHandler<CreateUserCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateUserCommand command, CancellationToken cancellationToken)
    {
        if (await userManager.FindByNameAsync(command.UserName) is not null)
        {
            return IdentityErrors.DuplicateUserName(command.UserName);
        }

        var permissions = await effectivePermissions.BasicOfRolesAsync(command.Roles, cancellationToken);
        var guard = AccessPolicyGuard.Validate(command.Roles, permissions);
        if (guard.IsFailure)
        {
            return guard.Error;
        }

        if (currentUser.Scope.CompanyId is not { } companyId)
        {
            return IdentityErrors.UserNotFound;
        }

        // D1/D2: حساب المندوب مربوط بمندوب الـ ERP، وفرعه فرعه هناك
        Domain.Salespersons.Salesperson? salesperson = null;
        var branchId = command.BranchId;
        if (AccessRules.IsRep(command.Roles))
        {
            var rep = await rules.RepSalespersonAsync(companyId, null, command.SalespersonId, command.BranchId, cancellationToken);
            if (rep.IsFailure)
            {
                return rep.Error;
            }

            salesperson = rep.Value;
            branchId = salesperson.BranchId;
        }
        else if (command.SalespersonId is not null)
        {
            return IdentityErrors.SalespersonOnlyForReps;
        }

        // إن لم يُحدد النطاق نأخذ النطاق الافتراضي لأعلى دور (الجدول 3-1)
        var level = command.ScopeLevel ?? command.Roles.Select(r => Roles.DefaultScope[r]).Max();
        var scopeCheck = AccessPolicyGuard.ValidateScope(level, branchId, command.TeamId, command.WarehouseId);
        if (scopeCheck.IsFailure)
        {
            return scopeCheck.Error;
        }

        var units = await rules.ValidateUnitsAsync(companyId, branchId, command.TeamId, command.WarehouseId, cancellationToken);
        if (units.IsFailure)
        {
            return units.Error;
        }

        var user = new AppUser
        {
            Id = SequentialGuid.New(),
            UserName = command.UserName.Trim(),
            FullName = salesperson?.Name ?? command.FullName.Trim(),
            Email = command.Email?.Trim(),
            PhoneNumber = command.PhoneNumber?.Trim(),
            CompanyId = companyId,
            ScopeLevel = (int)level,
            BranchId = branchId,
            TeamId = command.TeamId,
            WarehouseId = command.WarehouseId,

            // كلمة المرور مؤقتة يعرفها المسؤول، فنُلزم المستخدم بتغييرها عند أول دخول
            MustChangePassword = true,
        };

        var created = await userManager.CreateAsync(user, command.TemporaryPassword);
        if (!created.Succeeded)
        {
            return IdentityErrors.PasswordRejected(string.Join(" ", created.Errors.Select(e => e.Description)));
        }

        await userManager.AddToRolesAsync(user, command.Roles);
        if (salesperson is not null)
        {
            salesperson.LinkTo(user.Id);
            await db.SaveChangesAsync(cancellationToken);
        }

        return user.Id;
    }
}
