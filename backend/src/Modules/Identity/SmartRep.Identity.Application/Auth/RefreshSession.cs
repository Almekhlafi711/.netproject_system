using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Auth;

// ============================================================================
// تجديد الجلسة بتوكن التجديد، مع التدوير وكشف إعادة الاستخدام ومهلة الخمول (NFR-05).
// ============================================================================

public sealed record RefreshSessionCommand(string RefreshToken, string DeviceId, string? IpAddress) : ICommand<AuthResult>;

internal sealed class RefreshSessionValidator : AbstractValidator<RefreshSessionCommand>
{
    public RefreshSessionValidator()
    {
        RuleFor(c => c.RefreshToken).NotEmpty().MaximumLength(200);
        RuleFor(c => c.DeviceId).NotEmpty().MaximumLength(100);
    }
}

internal sealed partial class RefreshSessionHandler(
    IIdentityDbContext db,
    ITokenService tokenService,
    TokenIssuer tokenIssuer,
    IPolicyProvider policies,
    TimeProvider timeProvider,
    ILogger<RefreshSessionHandler> logger) : ICommandHandler<RefreshSessionCommand, AuthResult>
{
    public async Task<Result<AuthResult>> Handle(RefreshSessionCommand command, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var hash = tokenService.HashToken(command.RefreshToken);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);

        if (token is null)
        {
            return IdentityErrors.InvalidRefreshToken;
        }

        // كشف إعادة الاستخدام: توكن مُبطَل يُستخدم مجدداً يعني أن نسخة منه بيد طرف آخر.
        // نُبطل كل توكنات العائلة فيخرج الجميع، ويدخل المستخدم الحقيقي من جديد بكلمة مروره
        if (token.IsRevoked)
        {
            await RevokeFamilyAsync(token.FamilyId, now, "reuse-detected", cancellationToken);
            LogReuseDetected(logger, token.UserId, token.FamilyId);
            return IdentityErrors.InvalidRefreshToken;
        }

        // التوكن مربوط بالجهاز الذي صدر له؛ استخدامه من جهاز آخر مؤشر سرقة
        if (token.IsExpired(now) || !string.Equals(token.DeviceId, command.DeviceId, StringComparison.Ordinal))
        {
            return IdentityErrors.InvalidRefreshToken;
        }

        // مهلة الخمول: كل تجديد يصدر توكناً جديداً، فوقت إنشاء التوكن الحالي = آخر نشاط للمستخدم.
        // (الواجهات تجدد فقط عند وجود نشاط فعلي، لا في الخلفية)
        var idleMinutes = await policies.GetIntAsync(PolicyKeys.SessionIdleMinutes, 30, cancellationToken);
        var accessMinutes = await policies.GetIntAsync(PolicyKeys.AccessTokenMinutes, 15, cancellationToken);
        if (now - token.CreatedAtUtc > TimeSpan.FromMinutes(idleMinutes + accessMinutes))
        {
            token.Revoke(now, "idle-timeout");
            await db.SaveChangesAsync(cancellationToken);
            return IdentityErrors.SessionIdleTimeout;
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == token.UserId, cancellationToken);
        if (user is null || !user.IsActive || (user.LockoutEnd is { } lockoutEnd && lockoutEnd > now))
        {
            await RevokeFamilyAsync(token.FamilyId, now, "account-disabled", cancellationToken);
            return IdentityErrors.AccountDisabled;
        }

        var device = await db.UserDevices.AsNoTracking()
            .FirstOrDefaultAsync(d => d.UserId == user.Id && d.DeviceId == command.DeviceId, cancellationToken);
        if (device is { IsBlocked: true })
        {
            await RevokeFamilyAsync(token.FamilyId, now, "device-blocked", cancellationToken);
            return IdentityErrors.DeviceBlocked;
        }

        // التدوير: نصدر توكناً جديداً في نفس العائلة ونُبطل القديم مع ربطه بالجديد
        var (result, newTokenId) = await tokenIssuer.IssueAsync(user, command.DeviceId, token.FamilyId, command.IpAddress, cancellationToken);
        token.Revoke(now, "rotated", newTokenId);
        await db.SaveChangesAsync(cancellationToken);
        return result;
    }

    private async Task RevokeFamilyAsync(Guid familyId, DateTime now, string reason, CancellationToken cancellationToken)
    {
        var family = await db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var t in family)
        {
            t.Revoke(now, reason);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refresh token reuse detected for user {UserId}, family {FamilyId}. Family revoked.")]
    private static partial void LogReuseDetected(ILogger logger, Guid userId, Guid familyId);
}
