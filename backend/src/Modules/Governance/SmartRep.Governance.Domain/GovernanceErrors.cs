using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Domain;

public static class GovernanceErrors
{
    public static Error ApprovalNotPermitted(string type) => Error.Forbidden(
        "Approval.NotPermitted",
        type == "DailyClosing"
            ? "اعتماد فروق الإغلاق اليومي يتطلب صلاحية «اعتماد فروق الإغلاق اليومي» إضافة إلى صلاحية البت في الاعتمادات."
            : "ليست لديك صلاحية البت في طلبات الاعتماد.");

    public static readonly Error PolicyNotFound = Error.NotFound("Gov.PolicyNotFound", "السياسة غير موجودة.");

    public static Error PolicyNotOwned(string category) => Error.Forbidden(
        "Gov.PolicyNotOwned",
        PolicyCategories.Technical.Contains(category)
            ? "السياسات التقنية (الأمن، التتبع، التنبؤ) يضبطها مسؤول التقنية ومسؤول النظام."
            : "السياسات التجارية (الاعتماد، الميدان، التخطيط، المبيعات) يضبطها المدير العام.");

    public static Error InvalidPolicyValue(string key, decimal? min, decimal? max) => Error.Validation(
        "Gov.InvalidPolicyValue",
        min is null && max is null
            ? $"القيمة غير صالحة لنوع السياسة «{key}»."
            : $"القيمة غير صالحة للسياسة «{key}». المسموح من {min} إلى {max}.");

    // ---------- الأرشيف ----------
    public static readonly Error ArchiveNotFound =
        Error.NotFound("Archive.NotFound", "السجل غير موجود في الأرشيف أو خارج نطاقك.");

    public static readonly Error ArchiveLocked = Error.BusinessRule(
        "Archive.Locked", "السجل مقفل (قراءة فقط). التعديل يتم بطلب تعديل يراجعه شخص آخر، أو بتجاوز المدير العام.");

    public static readonly Error ArchiveAlreadyLocked = Error.Conflict("Archive.AlreadyLocked", "السجل مقفل مسبقاً.");

    public static readonly Error ArchiveNotLocked = Error.BusinessRule(
        "Archive.NotLocked", "السجل مفتوح؛ يمكن إرفاق الملفات به مباشرة دون طلب تعديل.");

    public static readonly Error NoAttachments = Error.Validation("Archive.NoAttachments", "لا توجد ملفات لإرفاقها.");

    public static readonly Error OverrideReasonTooShort =
        Error.Validation("Archive.OverrideReason", "سبب التجاوز مطلوب (10 أحرف على الأقل).");

    public static readonly Error OverrideImpactRequired =
        Error.Validation("Archive.OverrideImpact", "وصف أثر التغيير مطلوب.");

    public static readonly Error EditRequestNotFound =
        Error.NotFound("Archive.RequestNotFound", "طلب التعديل غير موجود.");

    public static readonly Error RequestAlreadyReviewed =
        Error.Conflict("Archive.RequestReviewed", "تمت مراجعة الطلب مسبقاً.");

    /// <summary>BR-02.</summary>
    public static readonly Error CannotReviewOwnRequest = Error.BusinessRule(
        "BR-02.CannotReviewOwnRequest", "لا يجوز لك مراجعة طلب قدّمته بنفسك (فصل المهام).");

    public static readonly Error PendingRequestExists = Error.Conflict(
        "Archive.PendingRequestExists", "يوجد طلب تعديل معلق على هذا السجل بانتظار المراجعة.");

    public static Error InvalidFile(string fileName, string reason) =>
        Error.Validation("Archive.InvalidFile", $"الملف «{fileName}» مرفوض: {reason}");

    // ---------- الاعتمادات (FR-38) ----------
    public static readonly Error ApprovalNotFound = Error.NotFound("Approval.NotFound", "طلب الاعتماد غير موجود أو خارج نطاقك.");

    /// <summary>
    /// القرار من شاشة المستند ولا طلب مفتوح له: إما خارج النطاق، أو حُفظ المستند للتو وطلبه يُفتح في الخلفية خلال ثوانٍ (F2.2b).
    /// </summary>
    public static readonly Error SourceApprovalNotOpen = Error.NotFound(
        "Approval.NotOpen", "لا طلب اعتماد مفتوح لهذا المستند في نطاقك. إن حُفظ المستند للتو فطلبه يُفتح خلال ثوانٍ؛ أعد المحاولة بعد قليل.");

    public static readonly Error ApprovalClosed = Error.Conflict("Approval.Closed", "حُسم هذا الطلب مسبقاً.");

    public static readonly Error ApprovalSelfDecision = Error.BusinessRule("BR-02.SelfApproval", "لا يقرر المستخدم في طلب أنشأه بنفسه.");

    public static readonly Error ApprovalPartyDecision = Error.BusinessRule("BR-02.PartyApproval", "لا يقرر المستخدم في واقعة هو طرف فيها.");

    public static Error ApprovalLevelTooLow(string level) => Error.Forbidden(
        "Approval.LevelTooLow", $"الطلب الآن لدى مستوى «{level}»، وصلاحيتك أدنى منه.");

    public static readonly Error ApprovalNotAnApprover = Error.Forbidden("Approval.NotAnApprover", "دورك ليس من مستويات الاعتماد.");

    public static readonly Error ApprovalNoteRequired = Error.Validation("Approval.NoteRequired", "اذكر سبب الرفض أو الإعادة؛ يصل للمنشئ ويُحفظ في سجل الطلب.");
}
