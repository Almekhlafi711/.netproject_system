using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using SmartRep.Notifications.Application.Abstractions;
using SmartRep.Notifications.Application.Messaging;
using SmartRep.Notifications.Presentation;

namespace SmartRep.Notifications.Infrastructure.Realtime;

/// <summary>تنفيذ الدفع اللحظي عبر SignalR. الأخطاء تُسجَّل ولا تُفشل العملية الأصلية.</summary>
internal sealed partial class SignalRMessagingRealtime(
    IHubContext<NotificationsHub> hub,
    ILogger<SignalRMessagingRealtime> logger) : IMessagingRealtime
{
    public async Task MessagePostedAsync(IReadOnlyCollection<Guid> recipientIds, MessageResponse message, CancellationToken cancellationToken)
    {
        try
        {
            // الرسالة تُرسل بصيغة واحدة للجميع؛ كل واجهة تحدد «رسالتي أم لا» بمقارنة المرسل بنفسها
            await hub.Clients.Groups(recipientIds.Select(NotificationsHub.UserGroup).ToList())
                .SendAsync("MessagePosted", message with { IsMine = false }, cancellationToken);
        }
#pragma warning disable CA1031 // الدفع اللحظي تحسين لا يجوز أن يُفشل حفظ الرسالة
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogPushFailed(logger, "MessagePosted", ex);
        }
    }

    public async Task ConversationReadAsync(IReadOnlyCollection<Guid> recipientIds, Guid conversationId, Guid readerId, DateTime readAtUtc, CancellationToken cancellationToken)
    {
        try
        {
            await hub.Clients.Groups(recipientIds.Select(NotificationsHub.UserGroup).ToList())
                .SendAsync("ConversationRead", conversationId, readerId, readAtUtc, cancellationToken);
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogPushFailed(logger, "ConversationRead", ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Realtime push {Event} failed")]
    private static partial void LogPushFailed(ILogger logger, string @event, Exception exception);
}
