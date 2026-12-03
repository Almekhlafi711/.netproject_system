using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Application.Access;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Auth;

// ---------------------------------------------------------------------------
// الخروج: إبطال عائلة توكن التجديد كاملة (كل التوكنات الناتجة عن هذا الدخول).
// ---------------------------------------------------------------------------

public sealed record LogoutCommand(string RefreshToken) : ICommand;

internal sealed class LogoutHandler(IIdentityDbContext db, ITokenService tokenService, TimeProvider timeProvider)
    : ICommandHandler<LogoutCommand>
{
    public async Task<Result> Handle(LogoutCommand command, CancellationToken cancellationToken)
    {
        var hash = tokenService.HashToken(command.RefreshToken);
        var token = await db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);

        // الخروج ينجح دائماً حتى لو كان التوكن غير معروف: لا نكشف أي معلومة عن صلاحية التوكنات
        if (token is null)
        {
            return Result.Success();
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var family = await db.RefreshTokens
            .Where(t => t.FamilyId == token.FamilyId && t.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);
        foreach (var t in family)
        {
            t.Revoke(now, "logout");
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ---------------------------------------------------------------------------
// بيانات المستخدم الحالي: تستدعيها الواجهات عند فتح التطبيق لبناء القوائم حسب الصلاحيات.
// ---------------------------------------------------------------------------

public sealed record GetCurrentUserQuery : IQuery<UserProfile>;

internal sealed class GetCurrentUserHandler(IIdentityDbContext db, ICurrentUser currentUser, EffectivePermissions effectivePermissions)
    : IQueryHandler<GetCurrentUserQuery, UserProfile>
{
    public async Task<Result<UserProfile>> Handle(GetCurrentUserQuery query, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return IdentityErrors.UserNotFound;
        }

        var access = await effectivePermissions.OfUserAsync(userId, cancellationToken);
        return new UserProfile(
            user.Id, user.UserName!, user.FullName, access.Roles, access.Permissions, ((ScopeLevel)user.ScopeLevel).ToString(),
            user.CompanyId, user.BranchId, user.TeamId, user.WarehouseId, user.MustChangePassword);
    }
}

// ---------------------------------------------------------------------------
// تغيير كلمة المرور من المستخدم نفسه (F1.3): تنتهي جلساته على الأجهزة الأخرى، وتستمر جلسة هذا الجهاز.
// ---------------------------------------------------------------------------

public sealed record ChangePasswordCommand(string CurrentPassword, string NewPassword) : ICommand;

internal sealed class ChangePasswordValidator : AbstractValidator<ChangePasswordCommand>
{
    public ChangePasswordValidator()
    {
        RuleFor(c => c.CurrentPassword).NotEmpty().WithMessage("كلمة المرور الحالية مطلوبة.");
        RuleFor(c => c.NewPassword).NotEmpty().WithMessage("كلمة المرور الجديدة مطلوبة.")
            .MinimumLength(10).WithMessage("كلمة المرور يجب ألا تقل عن 10 أحرف.")
            .MaximumLength(128)
            .NotEqual(c => c.CurrentPassword).WithMessage("كلمة المرور الجديدة يجب أن تختلف عن الحالية.");
    }
}

internal sealed class ChangePasswordHandler(
    UserManager<AppUser> userManager,
    IIdentityDbContext db,
    ICurrentUser currentUser,
    ISecurityStampCache stampCache,
    TimeProvider timeProvider) : ICommandHandler<ChangePasswordCommand>
{
    public async Task<Result> Handle(ChangePasswordCommand command, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(currentUser.UserId.ToString());
        if (user is null)
        {
            return Result.Failure(IdentityErrors.UserNotFound);
        }

        // ChangePasswordAsync يتحقق من الحالية ويطبق قواعد قوة كلمة المرور ويغيّر بصمة الأمان
        var result = await userManager.ChangePasswordAsync(user, command.CurrentPassword, command.NewPassword);
        if (!result.Succeeded)
        {
            return Result.Failure(IdentityErrors.PasswordRejected(string.Join(" ", result.Errors.Select(e => e.Description))));
        }

        user.MustChangePassword = false;
        await userManager.UpdateAsync(user);

        // من عرف كلمة المرور القديمة لا تبقى له جلسة: جلسات الأجهزة الأخرى لا تتجدد، وتوكنات وصولها تُرفض بالبصمة الجديدة.
        // وجلسة هذا الجهاز تستمر: توكن تجديدها يصدر توكن وصول بالبصمة الجديدة
        await db.RevokeSessionsAsync(
            user.Id, "password-changed", timeProvider.GetUtcNow().UtcDateTime, currentUser.DeviceId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await stampCache.InvalidateAsync(user.Id, cancellationToken);
        return Result.Success();
    }
}
