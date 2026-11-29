using SmartRep.Notifications.Application.Messaging;

namespace SmartRep.Notifications.Application.Abstractions;

/// <summary>
/// دفع الأحداث لحظياً إلى واجهات المستخدمين المتصلين (رسالة جديدة، قراءة).
/// طبقة التطبيق لا تعرف SignalR؛ التنفيذ في البنية التحتية، ويمكن استبداله (مثلاً بإشعارات الهاتف).
/// فشل الدفع لا يُفشل العملية: الرسالة محفوظة، والواجهة ستجلبها عند التحديث التالي.
/// </summary>
public interface IMessagingRealtime
{
    Task MessagePostedAsync(IReadOnlyCollection<Guid> recipientIds, MessageResponse message, CancellationToken cancellationToken);

    Task ConversationReadAsync(IReadOnlyCollection<Guid> recipientIds, Guid conversationId, Guid readerId, DateTime readAtUtc, CancellationToken cancellationToken);
}
