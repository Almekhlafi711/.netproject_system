using SmartRep.SharedKernel.Domain;

namespace SmartRep.SharedKernel.Contracts;

/// <summary>
/// أنواع الطلبات الخاضعة لدورة الاعتماد: المفتاح الذي يرفع به المستند طلبه، وتُسجَّل به آثار كل وحدة. هنا في النواة المشتركة
/// لأن المستند نفسه (في نطاق وحدته) يرفع حدث طلبه وسحبه (F2.2b).
/// </summary>
public static class ApprovalTypes
{
    public const string SalesInvoice = "SalesInvoice";
    public const string SalesReturn = "SalesReturn";
    public const string Expense = "Expense";
    public const string DailyClosing = "DailyClosing";
    public const string Custody = "Custody";
    public const string PartnerOrder = "PartnerOrder";

    /// <summary>توصية وقائية مقبولة من مدير المبيعات تنتظر اعتماد المدير العام قبل تطبيقها (FR-31 / UC-35).</summary>
    public const string Recommendation = "Recommendation";

    /// <summary>فرق استلام تحويل مخزون بعد سماع الطرف المنسوب إليه (F5.5، D5.7): يعتمده مستقل بصلاحية اعتماد الفروق (D5.8).</summary>
    public const string TransferVariance = "TransferVariance";
}

/// <summary>
/// طلب مستندٌ الاعتماد (F2.2b، NFR-07): يرفعه المستند نفسه حين يدخل «بانتظار الاعتماد»، فيُحفظ معه في معاملة وحدته (الـ Outbox)،
/// ثم يفتح محرك الاعتماد الطلب منه في الخلفية. فلا مستند معلّق بلا طلب، ولا طلب لمستند لم يُحفظ.
/// ماذا (النوع والمستند)، وكم (المبلغ الذي تُحدَّد به درجة الاعتماد)، ومن (المنشئ ونطاقه، لتحديد المعتمِدين ومنع اعتماده لطلبه).
/// <paramref name="Parties"/>: أطراف الواقعة غير المنشئ (D5.8)، فلا يقررون فيها ولا يُبدأ بمستوى ليس فيه غيرهم.
/// </summary>
public sealed record ApprovalRequestedEvent(
    string Type,
    Guid SourceId,
    string Title,
    string? Reference,
    string Reason,
    decimal Amount,
    decimal DocumentValue,
    Guid CompanyId,
    Guid BranchId,
    Guid? TeamId,
    Guid RequestedById,
    string RequestedByName,
    IReadOnlyList<Guid>? Parties = null) : DomainEvent
{
    /// <summary>هل الطلب لهذا المستند ومن نوعه؟ يتحقق به المستند قبل رفعه.</summary>
    public bool IsFor(string type, Guid sourceId) => Type == type && SourceId == sourceId;
}

/// <summary>
/// سحب المنشئ طلب مستنده قبل القرار (ألغى المستند): يُرفع مع الإلغاء في معاملته، فيُلغي المحرك الطلب المفتوح بعده،
/// ولا يبقى طلب ينتظر قراراً في مستند ملغى.
/// </summary>
public sealed record ApprovalWithdrawnEvent(string Type, Guid SourceId, Guid WithdrawnById, string WithdrawnByName) : DomainEvent;

/// <summary>
/// نُفّذ أثر قرار كان قد تعذّر تنفيذه، بإعادة تنفيذ من صاحب الصلاحية في وحدة المستند (F5.5): يُسجّل المحرك «منفّذ» بعد
/// «تعذّر التنفيذ» ويبقى القرار ومعتمده كما هما.
/// </summary>
public sealed record ApprovalExecutionRecoveredEvent(string Type, Guid SourceId, string ExecutedByName) : DomainEvent;
