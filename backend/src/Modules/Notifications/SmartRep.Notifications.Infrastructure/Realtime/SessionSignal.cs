using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Notifications.Presentation;

namespace SmartRep.Notifications.Infrastructure.Realtime;

/// <summary>
/// تنفيذ <see cref="ISessionSignal"/>: حدث «SessionChanged» لمجموعة كل مستخدم في NotificationsHub،
/// فيجدد متصفحه المفتوح جلسته فوراً (تظهر الشاشات الممنوحة وتختفي المسحوبة). فشل الدفع لا يُفشل العملية:
/// التوكن القديم مرفوض أصلاً في الخادم، فأول طلب تالٍ يجدد الجلسة على أي حال.
/// </summary>
internal sealed partial class SessionSignal(IHubContext<NotificationsHub> hub, ILogger<SessionSignal> logger) : ISessionSignal
{
    public async Task SessionChangedAsync(IReadOnlyCollection<Guid> userIds, string reason, CancellationToken cancellationToken)
    {
        try
        {
            foreach (var userId in userIds.Distinct())
            {
                await hub.Clients.Group(NotificationsHub.UserGroup(userId)).SendAsync("SessionChanged", new { reason }, cancellationToken);
            }
        }
#pragma warning disable CA1031 // الإشارة تحسين للواجهة؛ الأمان لا يعتمد عليها
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogFailed(logger, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "SessionChanged push failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
