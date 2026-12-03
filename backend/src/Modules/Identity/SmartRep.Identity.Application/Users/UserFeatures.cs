using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Application.Access;
using SmartRep.Identity.Application.Auth;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Users;

// ============================================================================
// إدارة المستخدمين (UC-03): إنشاء، قائمة، تعديل الأدوار والنطاق، الإيقاف والتفعيل.
// كل تغيير أمني يغيّر بصمة الأمان، فتُرفض توكنات المستخدم القديمة فوراً (NFR-05).
// ============================================================================

public sealed record UserListItem(
    Guid Id, string UserName, string FullName, string? Email, string? PhoneNumber, IReadOnlyList<string> Roles,
    string ScopeLevel, Guid? BranchId, Guid? TeamId, Guid? WarehouseId, bool IsActive, bool IsLockedOut, bool MustChangePassword, DateTime? LastLoginAtUtc);

public sealed record GetUsersQuery(PageRequest Page, bool? IsActive, string? Role) : IQuery<PagedResult<UserListItem>>;

internal sealed class GetUsersHandler(IIdentityDbContext db, ICurrentUser currentUser, TimeProvider timeProvider)
    : IQueryHandler<GetUsersQuery, PagedResult<UserListItem>>
{
    public async Task<Result<PagedResult<UserListItem>>> Handle(GetUsersQuery query, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var companyId = currentUser.Scope.CompanyId;

        // المسؤول يرى مستخدمي شركته فقط
        var users = db.Users.AsNoTracking().Where(u => u.CompanyId == companyId);

        if (query.IsActive is { } isActive)
        {
            users = users.Where(u => u.IsActive == isActive);
        }

        if (!string.IsNullOrWhiteSpace(query.Role))
        {
            users = users.Where(u => u.UserRoles.Any(ur => ur.Role.Name == query.Role));
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            users = users.Where(u => u.UserName!.Contains(term) || u.FullName.Contains(term) || u.PhoneNumber!.Contains(term));
        }

        var total = await users.CountAsync(cancellationToken);
        var rows = await users
            .OrderBy(u => u.FullName)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .Select(u => new
            {
                u.Id, u.UserName, u.FullName, u.Email, u.PhoneNumber, u.ScopeLevel, u.BranchId, u.TeamId, u.WarehouseId,
                u.IsActive, u.LockoutEnd, u.MustChangePassword, u.LastLoginAtUtc,
                Roles = u.UserRoles.Select(ur => ur.Role.Name!).ToList(),
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(u => new UserListItem(
            u.Id, u.UserName!, u.FullName, u.Email, u.PhoneNumber, u.Roles, ((ScopeLevel)u.ScopeLevel).ToString(),
            u.BranchId, u.TeamId, u.WarehouseId, u.IsActive, u.LockoutEnd > now, u.MustChangePassword, u.LastLoginAtUtc)).ToList();

        return new PagedResult<UserListItem>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}

// ---------------------------------------------------------------------------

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
    Guid? WarehouseId) : ICommand<Guid>;

internal sealed class CreateUserValidator : AbstractValidator<CreateUserCommand>
{
    public CreateUserValidator()
    {
        RuleFor(c => c.UserName).NotEmpty().WithMessage("اسم المستخدم مطلوب.").MaximumLength(64)
            .Matches("^[a-zA-Z0-9._-]+$").WithMessage("اسم المستخدم يقبل الحروف اللاتينية والأرقام و . _ - فقط.");
        RuleFor(c => c.FullName).NotEmpty().WithMessage("الاسم الكامل مطلوب.").MaximumLength(150);
        RuleFor(c => c.Email).EmailAddress().When(c => !string.IsNullOrWhiteSpace(c.Email)).WithMessage("البريد الإلكتروني غير صحيح.");
        RuleFor(c => c.PhoneNumber).MaximumLength(30);
        RuleFor(c => c.TemporaryPassword).NotEmpty().MinimumLength(10).WithMessage("كلمة المرور المؤقتة لا تقل عن 10 أحرف.");
        RuleFor(c => c.Roles).NotEmpty().WithMessage("يجب اختيار دور واحد على الأقل.");
        RuleForEach(c => c.Roles).Must(r => Roles.ArabicNames.ContainsKey(r)).WithMessage("دور غير معروف: {PropertyValue}.");
    }
}

/// <summary>
/// إنشاء مستخدم (F1.4): وحدات نطاقه صحيحة، وهو وأدواره وفريقه الأول معاً أو لا شيء، فلا يبقى مستخدم بلا دور إن فشلت
/// إضافة الأدوار. والفريق الأول يُسجَّل في سجل التنقلات كأي تغيير لاحق، فيلحق به الهيكل (مشرف الفريق) وبقية الوحدات.
/// </summary>
internal sealed class CreateUserHandler(
    UserManager<AppUser> userManager,
    IIdentityDbContext db,
    EffectivePermissions effectivePermissions,
    ScopeAssignment scopeAssignment,
    Staffing.StaffingService staffing,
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

        // إن لم يُحدد النطاق نأخذ النطاق الافتراضي لأعلى دور (الجدول 3-1)
        var level = command.ScopeLevel ?? command.Roles.Select(r => Roles.DefaultScope[r]).Max();
        var scopeCheck = await scopeAssignment.ValidateAsync(
            currentUser.Scope.CompanyId, level, command.BranchId, command.TeamId, command.WarehouseId, cancellationToken);
        if (scopeCheck.IsFailure)
        {
            return scopeCheck.Error;
        }

        return await db.InTransactionAsync(() => CreateAsync(command, level), cancellationToken);
    }

    private async Task<Result<Guid>> CreateAsync(CreateUserCommand command, ScopeLevel level)
    {
        var user = new AppUser
        {
            Id = SequentialGuid.New(),
            UserName = command.UserName.Trim(),
            FullName = command.FullName.Trim(),
            Email = command.Email?.Trim(),
            PhoneNumber = command.PhoneNumber?.Trim(),
            CompanyId = currentUser.Scope.CompanyId,
            ScopeLevel = (int)level,
            BranchId = command.BranchId,
            WarehouseId = command.WarehouseId,

            // كلمة المرور مؤقتة يعرفها المسؤول، فنُلزم المستخدم بتغييرها عند أول دخول
            MustChangePassword = true,
        };
        staffing.ChangeTeam(user, command.TeamId, Staffing.StaffingService.KindOf(command.Roles), "الفريق الأول عند إنشاء المستخدم");

        var created = await userManager.CreateAsync(user, command.TemporaryPassword);
        if (!created.Succeeded)
        {
            return IdentityErrors.PasswordRejected(Describe(created));
        }

        var roles = await userManager.AddToRolesAsync(user, command.Roles);
        if (!roles.Succeeded)
        {
            return IdentityErrors.AccessNotSaved(Describe(roles));
        }

        return user.Id;
    }

    private static string Describe(IdentityResult result) => string.Join(" ", result.Errors.Select(e => e.Description));
}

// ---------------------------------------------------------------------------

public sealed record UpdateUserAccessCommand(
    Guid UserId,
    IReadOnlyList<string> Roles,
    ScopeLevel ScopeLevel,
    Guid? BranchId,
    Guid? TeamId,
    Guid? WarehouseId) : ICommand;

internal sealed class UpdateUserAccessValidator : AbstractValidator<UpdateUserAccessCommand>
{
    public UpdateUserAccessValidator()
    {
        RuleFor(c => c.Roles).NotEmpty().WithMessage("يجب اختيار دور واحد على الأقل.");
        RuleForEach(c => c.Roles).Must(r => Roles.ArabicNames.ContainsKey(r)).WithMessage("دور غير معروف: {PropertyValue}.");
        RuleFor(c => c.ScopeLevel).IsInEnum();
    }
}

/// <summary>
/// تعديل أدوار المستخدم ونطاقه (F1.4): وحدات النطاق صحيحة، والأدوار والنطاق والفريق والبصمة معاً أو لا شيء، فلا يفقد
/// المستخدم أدواره القديمة إن فشلت إضافة الجديدة.
/// </summary>
internal sealed class UpdateUserAccessHandler(
    UserManager<AppUser> userManager,
    IIdentityDbContext db,
    EffectivePermissions effectivePermissions,
    ScopeAssignment scopeAssignment,
    ICurrentUser currentUser,
    ISecurityStampCache stampCache,
    Staffing.StaffingService staffing,
    ISessionSignal sessions) : ICommandHandler<UpdateUserAccessCommand>
{
    public async Task<Result> Handle(UpdateUserAccessCommand command, CancellationToken cancellationToken)
    {
        var applied = await db.InTransactionAsync(() => ApplyAsync(command, cancellationToken), cancellationToken);
        if (applied.IsFailure)
        {
            return applied;
        }

        // تغيير الصلاحيات أو النطاق = تغيير أمني: البصمة الجديدة (في المعاملة) تُبطل كل التوكنات الحالية للمستخدم،
        // وإشارة لحظية لمتصفحه المفتوح فيجدد جلسته وتظهر صلاحياته الجديدة فوراً
        await stampCache.InvalidateAsync(command.UserId, cancellationToken);
        await sessions.SessionChangedAsync([command.UserId], "access", cancellationToken);
        return Result.Success();
    }

    private async Task<Result> ApplyAsync(UpdateUserAccessCommand command, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(command.UserId.ToString());
        if (user is null || user.CompanyId != currentUser.Scope.CompanyId)
        {
            return Result.Failure(IdentityErrors.UserNotFound);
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

        var scopeCheck = await scopeAssignment.ValidateAsync(
            user.CompanyId, command.ScopeLevel, command.BranchId, command.TeamId, command.WarehouseId, cancellationToken);
        if (scopeCheck.IsFailure)
        {
            return scopeCheck;
        }

        var currentRoles = await userManager.GetRolesAsync(user);
        var saved = await userManager.RemoveFromRolesAsync(user, currentRoles.Except(command.Roles));
        if (saved.Succeeded)
        {
            saved = await userManager.AddToRolesAsync(user, command.Roles.Except(currentRoles));
        }

        if (saved.Succeeded)
        {
            user.ScopeLevel = (int)command.ScopeLevel;
            user.BranchId = command.BranchId;
            user.WarehouseId = command.WarehouseId;

            // تغيير الفريق يمر بخدمة التوزيع نفسها: سجل وحدث تلحق به العملاء والخطط والاعتمادات وقائد الفريق
            staffing.ChangeTeam(user, command.TeamId, Staffing.StaffingService.KindOf(command.Roles), "تعديل نطاق المستخدم من مسؤول النظام");
            saved = await userManager.UpdateAsync(user);
        }

        if (saved.Succeeded)
        {
            saved = await userManager.UpdateSecurityStampAsync(user);
        }

        return saved.Succeeded
            ? Result.Success()
            : Result.Failure(IdentityErrors.AccessNotSaved(string.Join(" ", saved.Errors.Select(e => e.Description))));
    }
}

// ---------------------------------------------------------------------------

public sealed record SetUserActiveCommand(Guid UserId, bool IsActive) : ICommand;

internal sealed class SetUserActiveHandler(
    UserManager<AppUser> userManager,
    IIdentityDbContext db,
    ICurrentUser currentUser,
    ISecurityStampCache stampCache,
    ISessionSignal sessions,
    TimeProvider timeProvider) : ICommandHandler<SetUserActiveCommand>
{
    public async Task<Result> Handle(SetUserActiveCommand command, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(command.UserId.ToString());
        if (user is null || user.CompanyId != currentUser.Scope.CompanyId)
        {
            return Result.Failure(IdentityErrors.UserNotFound);
        }

        if (command.UserId == currentUser.UserId && !command.IsActive)
        {
            return Result.Failure(Error.BusinessRule("Identity.CannotDisableSelf", "لا يمكنك إيقاف حسابك بنفسك."));
        }

        user.IsActive = command.IsActive;
        await userManager.UpdateAsync(user);

        // في الحالتين: الطلب المرفوض أثناء الإيقاف يخزّن مؤقتاً بصمة فارغة، فلو بقيت بعد إعادة التفعيل لرُفضت جلسته الجديدة
        await stampCache.InvalidateAsync(user.Id, cancellationToken);

        if (!command.IsActive)
        {
            // الإيقاف يسري فوراً: نُبطل كل توكنات التجديد ونغيّر البصمة لرفض توكنات الوصول الحالية
            var now = timeProvider.GetUtcNow().UtcDateTime;
            var tokens = await db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAtUtc == null).ToListAsync(cancellationToken);
            foreach (var token in tokens)
            {
                token.Revoke(now, "user-disabled");
            }

            await db.SaveChangesAsync(cancellationToken);
            await userManager.UpdateSecurityStampAsync(user);
            await stampCache.InvalidateAsync(user.Id, cancellationToken);

            // متصفحه المفتوح يحاول التجديد فيُرفض فيخرج فوراً
            await sessions.SessionChangedAsync([user.Id], "disabled", cancellationToken);
        }

        return Result.Success();
    }
}

// ---------------------------------------------------------------------------

/// <summary>
/// إعادة تعيين كلمة مرور مستخدم نسيها أو تسربت (من المسؤول)، مع إلزامه بتغييرها عند الدخول. تنتهي جلساته كلها (F1.3):
/// من أخذ كلمة المرور القديمة لا يبقى داخلاً بتوكن صدر قبل إعادة التعيين.
/// </summary>
public sealed record ResetUserPasswordCommand(Guid UserId, string TemporaryPassword) : ICommand;

internal sealed class ResetUserPasswordHandler(
    UserManager<AppUser> userManager,
    IIdentityDbContext db,
    ICurrentUser currentUser,
    ISecurityStampCache stampCache,
    ISessionSignal sessions,
    TimeProvider timeProvider) : ICommandHandler<ResetUserPasswordCommand>
{
    public async Task<Result> Handle(ResetUserPasswordCommand command, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(command.UserId.ToString());
        if (user is null || user.CompanyId != currentUser.Scope.CompanyId)
        {
            return Result.Failure(IdentityErrors.UserNotFound);
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var result = await userManager.ResetPasswordAsync(user, token, command.TemporaryPassword);
        if (!result.Succeeded)
        {
            return Result.Failure(IdentityErrors.PasswordRejected(string.Join(" ", result.Errors.Select(e => e.Description))));
        }

        user.MustChangePassword = true;
        await userManager.SetLockoutEndDateAsync(user, null);
        await userManager.UpdateAsync(user);

        // البصمة تغيّرت مع كلمة المرور فتُرفض توكنات الوصول، ولا يتجدد أي توكن تجديد صدر قبل الآن
        await db.RevokeSessionsAsync(user.Id, "password-reset", timeProvider.GetUtcNow().UtcDateTime, null, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await stampCache.InvalidateAsync(user.Id, cancellationToken);

        // متصفحه المفتوح يحاول التجديد فيُرفض فيخرج فوراً
        await sessions.SessionChangedAsync([user.Id], "password-reset", cancellationToken);
        return Result.Success();
    }
}
