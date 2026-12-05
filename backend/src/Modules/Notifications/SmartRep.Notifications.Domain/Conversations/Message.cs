using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Notifications.Domain.Conversations;

/// <summary>رسالة واحدة. غير قابلة للتعديل بعد الإرسال.</summary>
[NotAudited("رسائل بين المستخدمين، لا سجل تجاري")]
public sealed class Message
{
    internal Message(Guid id, Guid conversationId, Guid senderId, string body, MessagePriority priority, DateTime sentAtUtc)
    {
        Id = id;
        ConversationId = conversationId;
        SenderId = senderId;
        Body = body;
        Priority = priority;
        SentAtUtc = sentAtUtc;
    }

    private Message()
    {
    }

    public Guid Id { get; private set; }

    public Guid ConversationId { get; private set; }

    /// <summary>المستخدم المرسل.</summary>
    public Guid SenderId { get; private set; }

    public string Body { get; private set; } = null!;

    /// <summary>أولوية الرسالة.</summary>
    public MessagePriority Priority { get; private set; }

    /// <summary>وقت الإرسال (UTC).</summary>
    public DateTime SentAtUtc { get; private set; }
}
