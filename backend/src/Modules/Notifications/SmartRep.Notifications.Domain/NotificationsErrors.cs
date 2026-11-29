using SmartRep.SharedKernel.Results;

namespace SmartRep.Notifications.Domain;

/// <summary>أخطاء وحدة المراسلات والإشعارات.</summary>
public static class NotificationsErrors
{
    public static readonly Error ConversationNotFound =
        Error.NotFound("Notify.ConversationNotFound", "المحادثة غير موجودة.");

    public static readonly Error NotParticipant =
        Error.Forbidden("Notify.NotParticipant", "لست مشاركاً في هذه المحادثة.");

    public static readonly Error BroadcastIsReadOnly = Error.BusinessRule(
        "Notify.BroadcastIsReadOnly", "الإعلانات للقراءة فقط؛ المرسل وحده يضيف إليها.");

    public static readonly Error InvalidBody =
        Error.Validation("Notify.InvalidBody", "نص الرسالة مطلوب ولا يتجاوز 4000 حرف.");

    public static readonly Error RecipientNotFound =
        Error.NotFound("Notify.RecipientNotFound", "المستلم غير موجود أو موقوف.");

    public static readonly Error CannotMessageSelf =
        Error.Validation("Notify.CannotMessageSelf", "لا يمكنك مراسلة نفسك.");

    public static readonly Error RecipientsOutOfScope = Error.Forbidden(
        "Notify.RecipientsOutOfScope", "بعض المستلمين خارج نطاقك؛ المشرف يخاطب فريقه، ومدير المبيعات فرعه.");

    public static readonly Error NoRecipients =
        Error.Validation("Notify.NoRecipients", "اختر مستلماً واحداً على الأقل.");

    // ---------- ملاحظات الأداء (FR-39 / UC-29) ----------

    public static readonly Error NoteNotFound =
        Error.NotFound("Notify.NoteNotFound", "الملاحظة غير موجودة أو خارج نطاقك.");

    public static readonly Error InvalidNote =
        Error.Validation("Notify.InvalidNote", "نص الملاحظة مطلوب ولا يتجاوز 2000 حرف، والرد والنتيجة لا تتجاوز 1000 حرف.");

    public static readonly Error InvalidFollowUp =
        Error.Validation("Notify.InvalidFollowUp", "موعد المتابعة لا يكون في الماضي.");

    public static readonly Error NoteToSelf =
        Error.Validation("Notify.NoteToSelf", "لا تُكتب ملاحظة أداء للنفس.");

    public static readonly Error NoteRepOutOfScope = Error.Forbidden(
        "Notify.NoteRepOutOfScope", "المندوب خارج نطاقك؛ المشرف يكتب لمناديب فريقه، ومدير المبيعات لمناديب فرعه.");

    public static readonly Error NotARep =
        Error.Validation("Notify.NotARep", "ملاحظات الأداء تُكتب للمناديب الميدانيين فقط.");

    public static readonly Error NotNoteRecipient =
        Error.Forbidden("Notify.NotNoteRecipient", "الاطلاع والرد للمندوب صاحب الملاحظة فقط.");

    public static readonly Error NoteAlreadyAcknowledged =
        Error.Conflict("Notify.NoteAlreadyAcknowledged", "سبق الاطلاع على هذه الملاحظة والرد عليها.");

    public static readonly Error NoteAlreadyResolved =
        Error.Conflict("Notify.NoteAlreadyResolved", "أُغلقت متابعة هذه الملاحظة.");

    public static readonly Error RepCannotResolve =
        Error.Forbidden("Notify.RepCannotResolve", "يُغلق المتابعةَ المشرفُ لا المندوب.");
}
