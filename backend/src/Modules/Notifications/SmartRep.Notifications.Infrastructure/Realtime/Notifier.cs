using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Notifications.Application.Alerts;
using SmartRep.Notifications.Domain.Alerts;
using SmartRep.Notifications.Infrastructure.Persistence;
using SmartRep.Notifications.Presentation;

namespace SmartRep.Notifications.Infrastructure.Realtime;

/// <summary>
/// تنفيذ <see cref="INotifier"/>: يحفظ إشعاراً لكل مستلم في notify.UserNotifications ثم يدفعه لحظياً
/// لمجموعة المستخدم في NotificationsHub (حدث «Notification»). فشل الدفع يُسجَّل ولا يُفشل العملية.
/// </summary>
internal sealed partial class Notifier(
    NotificationsDbContext db, IHubContext<NotificationsHub> hub, TimeProvider time, ILogger<Notifier> logger) : INotifier
{
    public async Task NotifyAsync(IReadOnlyCollection<Guid> userIds, NotificationMessage message, CancellationToken cancellationToken)
    {
        var recipients = userIds.Distinct().ToList();
        if (recipients.Count == 0)
        {
            return;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var json = message.Params is { Count: > 0 } ? JsonSerializer.Serialize(message.Params) : null;
        var rows = recipients.Select(u => UserNotification.Create(u, message.Kind, message.Title, message.Body, message.Level.ToString(), message.Screen, json, now)).ToList();
        db.UserNotifications.AddRange(rows);
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            foreach (var row in rows)
            {
                await hub.Clients.Group(NotificationsHub.UserGroup(row.UserId)).SendAsync(
                    "Notification",
                    new AlertItem(row.Id, row.Kind, row.Title, row.Body, row.Level, row.Screen, message.Params, row.CreatedAtUtc, false),
                    cancellationToken);
            }
        }
#pragma warning disable CA1031 // الدفع اللحظي تحسين؛ الإشعار محفوظ ويظهر عند فتح الجرس
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogPushFailed(logger, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Realtime push of a notification failed")]
    private static partial void LogPushFailed(ILogger logger, Exception exception);
}
