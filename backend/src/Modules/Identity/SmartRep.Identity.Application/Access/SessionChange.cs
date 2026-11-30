using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Identity.Application.Abstractions;

namespace SmartRep.Identity.Application.Access;

internal static class SessionChange
{
    /// <summary>التوكن القائم يُرفض في الطلب التالي، والمتصفح المفتوح يجدد جلسته فوراً بالصلاحيات الجديدة.</summary>
    public static async Task NotifyAsync(ISecurityStampCache stampCache, ISessionSignal sessions, Guid userId, CancellationToken cancellationToken)
    {
        await stampCache.InvalidateAsync(userId, cancellationToken);
        await sessions.SessionChangedAsync([userId], "permissions", cancellationToken);
    }
}
