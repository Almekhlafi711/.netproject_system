using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Notifications.Domain.Conversations;

/// <summary>مشارك في محادثة. آخر وقت قراءة يحدد عدد الرسائل غير المقروءة.</summary>
[NotAudited("المشاركون في مراسلة ووقت قراءة كلٍّ منهم، لا سجل تجاري")]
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
