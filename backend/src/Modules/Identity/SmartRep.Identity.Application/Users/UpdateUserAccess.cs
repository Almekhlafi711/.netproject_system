using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Application.Access;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Users;

public sealed record UpdateUserAccessCommand(
    Guid UserId,
    IReadOnlyList<string> Roles,
    ScopeLevel ScopeLevel,
    Guid? BranchId,
    Guid? TeamId,
    Guid? WarehouseId,
    Guid? SalespersonId = null) : ICommand;

internal sealed class UpdateUserAccessValidator : AbstractValidator<UpdateUserAccessCommand>
{
    public UpdateUserAccessValidator()
    {
        RuleFor(c => c.Roles).NotEmpty().WithMessage("يجب اختيار دور واحد على الأقل.");
        RuleForEach(c => c.Roles).Must(r => Roles.ArabicNames.ContainsKey(r)).WithMessage("دور غير معروف: {PropertyValue}.");
        RuleFor(c => c.ScopeLevel).IsInEnum();
    }
}

internal sealed class UpdateUserAccessHandler(
    UserManager<AppUser> userManager,
    IIdentityDbContext db,
    EffectivePermissions effectivePermissions,
    AccessRules rules,
    ICurrentUser currentUser,
    ISecurityStampCache stampCache,
    Staffing.StaffingService staffing,
    ISessionSignal sessions) : ICommandHandler<UpdateUserAccessCommand>
{
    public async Task<Result> Handle(UpdateUserAccessCommand command, CancellationToken cancellationToken)
    {
        // D4: لا يغيّر أحد أدواره أو نطاقه بنفسه
        if (command.UserId == currentUser.UserId)
        {
            return Result.Failure(IdentityErrors.CannotChangeOwnAccess);
        }

        var user = await userManager.FindByIdAsync(command.UserId.ToString());
        if (user is null || user.CompanyId != currentUser.Scope.CompanyId || user.CompanyId is not { } companyId)
        {
            return Result.Failure(IdentityErrors.UserNotFound);
        }

        // D1/D2: المندوب مربوط بمندوب الـ ERP وفرعه فرعه هناك؛ ومن لم يعد مندوباً يُفك ربطه
        var linked = await db.Salespersons.FirstOrDefaultAsync(s => s.UserId == user.Id, cancellationToken);
        Domain.Salespersons.Salesperson? salesperson = null;
        var branchId = command.BranchId;
        if (AccessRules.IsRep(command.Roles))
        {
            var rep = await rules.RepSalespersonAsync(companyId, user.Id, command.SalespersonId, command.BranchId, cancellationToken);
            if (rep.IsFailure)
            {
                return Result.Failure(rep.Error);
            }

            salesperson = rep.Value;
            branchId = salesperson.BranchId;
        }
        else if (command.SalespersonId is not null)
        {
            return Result.Failure(IdentityErrors.SalespersonOnlyForReps);
        }

        var permissions = await effectivePermissions.BasicOfRolesAsync(command.Roles, cancellationToken);
        var guard = AccessPolicyGuard.Validate(command.Roles, permissions);
        if (guard.IsFailure)
        {
            return guard;
        }

        // الصلاحيات الإضافية السارية تبقى للموظف بعد تغيير وظيفته، فتُفحص مع الأدوار الجديدة كذلك
        var grants = await effectivePermissions.ActiveGrantsAsync([user.Id], cancellationToken);
        if (grants.TryGetValue(user.Id, out var additional)
            && AccessPolicyGuard.Validate(command.Roles, [.. permissions, .. additional.Select(g => g.Permission)]).IsFailure)
        {
            return Result.Failure(IdentityErrors.GrantsConflictWithRoles);
        }

        var scopeCheck = AccessPolicyGuard.ValidateScope(command.ScopeLevel, branchId, command.TeamId, command.WarehouseId);
        if (scopeCheck.IsFailure)
        {
            return scopeCheck;
        }

        var units = await rules.ValidateUnitsAsync(companyId, branchId, command.TeamId, command.WarehouseId, cancellationToken);
        if (units.IsFailure)
        {
            return units;
        }

        if (linked is not null && !ReferenceEquals(linked, salesperson))
        {
            // فك الربط القديم يُحفظ أولاً، فلا يتعارض مع الربط الجديد في الفهرس الفريد على الحساب
            linked.Unlink();
            await db.SaveChangesAsync(cancellationToken);
        }

        salesperson?.LinkTo(user.Id);

        var currentRoles = await userManager.GetRolesAsync(user);
        await userManager.RemoveFromRolesAsync(user, currentRoles.Except(command.Roles));
        await userManager.AddToRolesAsync(user, command.Roles.Except(currentRoles));

        user.ScopeLevel = (int)command.ScopeLevel;
        user.BranchId = branchId;
        if (salesperson is not null)
        {
            user.FullName = salesperson.Name;
        }
        user.WarehouseId = command.WarehouseId;

        // تغيير الفريق يمر بخدمة التوزيع نفسها: سجل وحدث تلحق به العملاء والخطط والاعتمادات وقائد الفريق
        staffing.ChangeTeam(user, command.TeamId, Staffing.StaffingService.KindOf(command.Roles), "تعديل نطاق المستخدم من مسؤول النظام");
        await userManager.UpdateAsync(user);

        // تغيير الصلاحيات أو النطاق = تغيير أمني: بصمة جديدة تُبطل كل التوكنات الحالية للمستخدم،
        // وإشارة لحظية لمتصفحه المفتوح فيجدد جلسته وتظهر صلاحياته الجديدة فوراً
        await userManager.UpdateSecurityStampAsync(user);
        await stampCache.InvalidateAsync(user.Id, cancellationToken);
        await sessions.SessionChangedAsync([user.Id], "access", cancellationToken);
        return Result.Success();
    }
}
