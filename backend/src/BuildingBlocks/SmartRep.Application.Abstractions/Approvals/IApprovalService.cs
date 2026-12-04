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

/// <summary>
/// نتيجة قرار معتمِد واحد: نهائي أو أُحيل للمستوى التالي. Execution حالة تنفيذ أثره: None (لم يُحسم)، Pending (حُسم والأثر
/// يُنفَّذ في الخلفية)، Executed، Failed.
/// </summary>
public sealed record DecisionResult(Guid RequestId, string Status, int CurrentLevel, int RequiredLevel, bool Final, string Execution);

/// <summary>
/// محرك الاعتماد والتصعيد (FR-38، UC-21): تنفّذه وحدة الحوكمة. أي عملية تتجاوز صلاحية منفذها تُقدَّم هنا،
/// فيحدد المحرك المستوى المطلوب حسب السياسة، ويُشعر المعتمِدين، ويصعّد آلياً عند تجاوز المهلة.
/// والقرار النهائي يُحفظ مع حدثه في معاملة واحدة، ثم يُنفَّذ أثره بعده عبر <see cref="IApprovalEffect"/> الخاص بالنوع (F2.2).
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
/// أثر القرار في الوحدة صاحبة المستند (ترحيل الفاتورة، اعتماد المصروف، إقفال الرحلة...)، بالعقد الذي فصل «معتمد» عن «منفّذ»
/// (الحالة 3.8.3، F2.2):
/// <list type="bullet">
/// <item>يُستدعى <b>بعد</b> حفظ القرار، في الخلفية من الـ Outbox، بلا مستخدم حالي؛ فالمعتمِد يصل في <see cref="ApprovalOutcome"/>.</item>
/// <item>يطبّق الأثر في معاملة الوحدة نفسها: كله أو لا شيء.</item>
/// <item><b>آمن للتكرار:</b> قد يصل القرار نفسه مرة ثانية (انقطع الخادم بعد الأثر وقبل تسجيل نتيجته)؛ فإن كان المستند قد
/// خرج من «بانتظار الاعتماد» بهذا القرار يُعاد النجاح دون تطبيق شيء.</item>
/// <item>الفشل المتوقع (نقص مخزون، مستند أُلغي) يُعاد <see cref="Result"/> فاشلاً، فيصير الطلب «تعذّر التنفيذ» برسالته سبباً.
/// والاستثناء خلل عابر تُعاد المحاولة بعده.</item>
/// </list>
/// </summary>
public interface IApprovalEffect
{
    string Type { get; }

    Task<Result> ApplyAsync(ApprovalOutcome outcome, CancellationToken cancellationToken);
}
