using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Notifications.Domain.Conversations;

public enum ConversationType
{
    /// <summary>محادثة ثنائية بين مستخدمَين.</summary>
    Direct = 0,

    /// <summary>إعلان من مسؤول إلى جمهور (فريق، فرع، الشركة...). المرسل وحده يكتب فيه.</summary>
    Broadcast = 1,
}

public enum MessagePriority
{
    Normal = 0,
    High = 1,
    Urgent = 2,
}

/// <summary>جمهور الإعلان، ويحدد من يجوز للمرسل مخاطبتهم حسب نطاقه.</summary>
public enum BroadcastAudience
{
    Team = 0,
    Branch = 1,
    Company = 2,
    Selected = 3,
}

/// <summary>
/// المحادثة (FR-39: «إشعارات حسب الحدث والنطاق، ومراسلات داخلية، وملاحظات أداء المشرف»).
/// جذر تجميع يضم المشاركين والرسائل: لا تُضاف رسالة إلا عبره، فيُضمن أن المرسل مشارك فعلاً.
/// الرسائل لا تُعدَّل ولا تُحذف بعد إرسالها (سجل اتصال مؤسسي يمكن الرجوع إليه).
/// </summary>
public sealed class Conversation : AggregateRoot
{
    public const int MaxBodyLength = 4000;

    private readonly List<ConversationParticipant> _participants = [];
    private readonly List<Message> _messages = [];

    private Conversation(Guid id, Guid companyId, ConversationType type, string subject, Guid createdBy, DateTime nowUtc)
        : base(id)
    {
        CompanyId = companyId;
        Type = type;
        Subject = subject;
        CreatedBy = createdBy;
        CreatedAtUtc = nowUtc;
        LastMessageAtUtc = nowUtc;
    }

    private Conversation()
    {
    }

    public Guid CompanyId { get; private set; }

    public ConversationType Type { get; private set; }

    /// <summary>موضوع المحادثة أو عنوان الإعلان.</summary>
    public string Subject { get; private set; } = null!;

    public Guid CreatedBy { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    /// <summary>وقت آخر رسالة (UTC) لترتيب المحادثات.</summary>
    public DateTime LastMessageAtUtc { get; private set; }

    /// <summary>جمهور الإعلان (فارغ في المحادثة العادية).</summary>
    public BroadcastAudience? Audience { get; private set; }

    public IReadOnlyCollection<ConversationParticipant> Participants => _participants;

    /// <summary>الرسائل المضافة في هذا الطلب فقط (القراءة تتم باستعلام مرقّم منفصل، لا بتحميل كل الرسائل).</summary>
    public IReadOnlyCollection<Message> NewMessages => _messages;

    public static Conversation StartDirect(Guid companyId, Guid userA, Guid userB, DateTime nowUtc)
    {
        var conversation = new Conversation(SequentialGuid.New(), companyId, ConversationType.Direct, "محادثة", userA, nowUtc);
        conversation._participants.Add(new ConversationParticipant(conversation.Id, userA, nowUtc));
        conversation._participants.Add(new ConversationParticipant(conversation.Id, userB, nowUtc));
        return conversation;
    }

    public static Conversation StartBroadcast(
        Guid companyId, Guid senderId, string subject, BroadcastAudience audience, IEnumerable<Guid> recipientIds, DateTime nowUtc)
    {
        var conversation = new Conversation(SequentialGuid.New(), companyId, ConversationType.Broadcast, subject.Trim(), senderId, nowUtc)
        {
            Audience = audience,
        };
        conversation._participants.Add(new ConversationParticipant(conversation.Id, senderId, nowUtc));
        foreach (var recipient in recipientIds.Where(r => r != senderId).Distinct())
        {
            conversation._participants.Add(new ConversationParticipant(conversation.Id, recipient, nowUtc));
        }

        return conversation;
    }

    public bool IsParticipant(Guid userId) => _participants.Any(p => p.UserId == userId);

    /// <summary>إرسال رسالة. القواعد: المرسل مشارك، والإعلان يكتب فيه منشئه فقط، والنص غير فارغ.</summary>
    public Result<Message> Post(Guid senderId, string body, MessagePriority priority, DateTime nowUtc)
    {
        if (!IsParticipant(senderId))
        {
            return NotificationsErrors.NotParticipant;
        }

        if (Type == ConversationType.Broadcast && senderId != CreatedBy)
        {
            return NotificationsErrors.BroadcastIsReadOnly;
        }

        var text = body.Trim();
        if (text.Length == 0 || text.Length > MaxBodyLength)
        {
            return NotificationsErrors.InvalidBody;
        }

        var message = new Message(SequentialGuid.New(), Id, senderId, text, priority, nowUtc);
        _messages.Add(message);
        LastMessageAtUtc = nowUtc;

        // المرسل قرأ رسالته بطبيعة الحال
        _participants.First(p => p.UserId == senderId).MarkRead(nowUtc);

        Raise(new MessagePostedDomainEvent(Id, message.Id, senderId, priority));
        return message;
    }

    public void MarkRead(Guid userId, DateTime nowUtc) =>
        _participants.FirstOrDefault(p => p.UserId == userId)?.MarkRead(nowUtc);
}

/// <summary>مشارك في محادثة. آخر وقت قراءة يحدد عدد الرسائل غير المقروءة.</summary>
public sealed class ConversationParticipant
{
    internal ConversationParticipant(Guid conversationId, Guid userId, DateTime nowUtc)
    {
        ConversationId = conversationId;
        UserId = userId;
        JoinedAtUtc = nowUtc;
    }

    private ConversationParticipant()
    {
    }

    public Guid ConversationId { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>وقت الانضمام للمحادثة (UTC).</summary>
    public DateTime JoinedAtUtc { get; private set; }

    /// <summary>آخر قراءة (UTC)؛ الرسائل بعده غير مقروءة.</summary>
    public DateTime? LastReadAtUtc { get; private set; }

    internal void MarkRead(DateTime nowUtc) => LastReadAtUtc = nowUtc;
}

/// <summary>رسالة واحدة. غير قابلة للتعديل بعد الإرسال.</summary>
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

/// <summary>رسالة جديدة أُرسلت: ستستخدمه خدمة SignalR لدفع الرسالة لحظياً للمستلمين (دورة S3).</summary>
public sealed record MessagePostedDomainEvent(Guid ConversationId, Guid MessageId, Guid SenderId, MessagePriority Priority) : DomainEvent;
