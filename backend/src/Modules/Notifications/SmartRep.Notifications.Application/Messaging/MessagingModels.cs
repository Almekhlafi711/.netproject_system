namespace SmartRep.Notifications.Application.Messaging;

/// <summary>جهة اتصال في قائمة المراسلات، مع ملخص المحادثة الثنائية معها إن وجدت.</summary>
public sealed record ContactResponse(
    Guid UserId,
    string FullName,
    IReadOnlyList<string> Roles,
    Guid? ConversationId,
    int UnreadCount,
    DateTime? LastMessageAtUtc,
    string? LastMessagePreview,
    bool LastMessageIsMine);

/// <summary>إعلان (محادثة جماعية للقراءة) في قائمة الإعلانات.</summary>
public sealed record BroadcastResponse(
    Guid ConversationId,
    string Subject,
    string Audience,
    Guid SenderId,
    string SenderName,
    int RecipientsCount,
    int UnreadCount,
    DateTime LastMessageAtUtc,
    string? LastMessagePreview);

/// <summary>رسالة في نافذة المحادثة.</summary>
public sealed record MessageResponse(
    Guid Id,
    Guid ConversationId,
    Guid SenderId,
    string SenderName,
    string Body,
    string Priority,
    DateTime SentAtUtc,
    bool IsMine,

    // هل قرأها كل الأطراف الآخرون (علامة ✓✓ زرقاء في الواجهة)
    bool IsRead);

public sealed record MessagesPage(Guid ConversationId, IReadOnlyList<MessageResponse> Items, bool HasMore);
