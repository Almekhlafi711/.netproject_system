using SmartRep.SharedKernel.Results;

namespace SmartRep.Application.Abstractions.Approvals;

/// <summary>أنواع الطلبات الخاضعة لدورة الاعتماد (المفتاح الذي تُسجَّل به آثار كل وحدة).</summary>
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

    /// <summary>
    /// صلاحية إضافية يشترطها القرار في نوع بعينه فوق «البت في طلبات الاعتماد»:
    /// فروق الإغلاق اليومي نقد في يد المندوب، فيعتمدها من مُنح «اعتماد فروق الإغلاق» وحده.
    /// </summary>
    public static string? DecisionPermission(string type) => type switch
    {
        DailyClosing => Security.Permissions.Field.ClosingApprove,
        Recommendation => Security.Permissions.Profitability.RecommendationsDecide,
        _ => null,
    };
}

public enum ApprovalDecision
{
    Approve = 0,
    Reject = 1,

    /// <summary>إعادة للمنشئ للتعديل (يُلغى الطلب الحالي، وللمنشئ أن يصحح ويعيد التقديم).</summary>
    Return = 2,
}

/// <summary>
/// طلب اعتماد جديد من وحدة ما: ماذا (النوع والمستند)، وكم (المبلغ الذي تُحدَّد به درجة الاعتماد)،
/// ومن (المنشئ ونطاقه، لتحديد المعتمِدين المخوّلين ومنع اعتماد المنشئ لطلبه).
/// </summary>
public sealed record ApprovalSubmission(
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
    string RequestedByName);

/// <summary>القرار النهائي كما يصل للوحدة صاحبة المستند لتنفّذ أثره.</summary>
public sealed record ApprovalOutcome(Guid RequestId, string Type, Guid SourceId, ApprovalDecision Decision, Guid DecidedById, string DecidedByName, string? Note);

/// <summary>نتيجة قرار معتمِد واحد: نهائي (نُفّذ الأثر) أو أُحيل للمستوى التالي.</summary>
public sealed record DecisionResult(Guid RequestId, string Status, int CurrentLevel, int RequiredLevel, bool Final);

/// <summary>
/// محرك الاعتماد والتصعيد (FR-38، UC-21): تنفّذه وحدة الحوكمة. أي عملية تتجاوز صلاحية منفذها تُقدَّم هنا،
/// فيحدد المحرك المستوى المطلوب حسب السياسة، ويُشعر المعتمِدين، ويصعّد آلياً عند تجاوز المهلة،
/// وعند القرار النهائي يستدعي <see cref="IApprovalEffect"/> الخاص بالنوع لينفّذ أثره في الوحدة صاحبة المستند.
/// </summary>
public interface IApprovalService
{
    Task<Guid> SubmitAsync(ApprovalSubmission submission, CancellationToken cancellationToken);

    /// <summary>قرار المستخدم الحالي على الطلب المفتوح لمستند معيّن (للشاشات التي تعرض المستند نفسه).</summary>
    Task<Result<DecisionResult>> DecideBySourceAsync(string type, Guid sourceId, ApprovalDecision decision, string? note, CancellationToken cancellationToken);

    /// <summary>إلغاء الطلب المفتوح لمستند (ألغاه منشئه قبل القرار).</summary>
    Task CancelAsync(string type, Guid sourceId, CancellationToken cancellationToken);
}

/// <summary>
/// أثر القرار في الوحدة صاحبة المستند (ترحيل الفاتورة، اعتماد المصروف، إقفال الرحلة...).
/// يُنفَّذ قبل حفظ القرار، فإن فشل (كنقص مخزون) لا يُسجَّل القرار ويبقى الطلب مفتوحاً.
/// </summary>
public interface IApprovalEffect
{
    string Type { get; }

    Task<Result> ApplyAsync(ApprovalOutcome outcome, CancellationToken cancellationToken);
}
