using Microsoft.EntityFrameworkCore;
using SmartRep.Identity.Application.Abstractions;

namespace SmartRep.Identity.Application.Auth;

/// <summary>
/// إنهاء جلسات المستخدم: إبطال توكنات التجديد السارية فلا تتجدد. توكن الوصول القائم يُرفض بتغيير البصمة أو بحظر الجهاز،
/// لا من هنا. الحفظ على المستدعي، ليكون مع بقية تغييره.
/// </summary>
internal static class SessionRevocation
{
    /// <summary>يبطل توكنات التجديد السارية للمستخدم بسبب يُحفظ معها، إلا توكنات جهاز تبقى جلسته (<c>exceptDeviceId</c>:
    /// تغيير المستخدم كلمة مروره من جلسته الحالية)؛ و<c>null</c> يبطلها كلها.</summary>
    public static async Task RevokeSessionsAsync(
        this IIdentityDbContext db,
        Guid userId,
        string reason,
        DateTime nowUtc,
        string? exceptDeviceId,
        CancellationToken cancellationToken)
    {
        var tokens = await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAtUtc == null && (exceptDeviceId == null || t.DeviceId != exceptDeviceId))
            .ToListAsync(cancellationToken);

        foreach (var token in tokens)
        {
            token.Revoke(nowUtc, reason);
        }
    }
}
