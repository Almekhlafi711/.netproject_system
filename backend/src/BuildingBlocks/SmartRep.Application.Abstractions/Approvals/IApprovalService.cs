using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Application.Abstractions.Approvals;

public enum ApprovalDecision
{
    Approve = 0,
    Reject = 1,

    /// <summary>إعادة للمنشئ للتعديل (يُلغى الطلب الحالي، وللمنشئ أن يصحح ويعيد التقديم).</summary>
    Return = 2,
}

/// <summary>القرار النهائي كما يصل للوحدة صاحبة المستند لتنفّذ أثره.</summary>
public sealed record ApprovalOutcome(Guid RequestId, string Type, Guid SourceId, ApprovalDecision Decision, Guid DecidedById, string DecidedByName, string? Note);

/// <summary>
/// نتيجة قرار معتمِد واحد: نهائي أو أُحيل للمستوى التالي. Execution حالة تنفيذ أثره: None (لم يُحسم)، Pending (حُسم والأثر
/// يُنفَّذ في الخلفية)، Executed، Failed.
/// </summary>
public sealed record DecisionResult(Guid RequestId, string Status, int CurrentLevel, int RequiredLevel, bool Final, string Execution);

/// <summary>
/// محرك الاعتماد والتصعيد (FR-38، UC-21): تنفّذه وحدة الحوكمة. المستند الذي يتجاوز صلاحية منفذه يطلب اعتماده بحدث
/// <see cref="ApprovalRequestedEvent"/> في معاملته، ويسحبه عند إلغائه بـ
/// <see cref="ApprovalWithdrawnEvent"/> (F2.2b)؛ فيفتح المحرك الطلب أو يلغيه، ويحدد المستوى حسب السياسة،
/// ويُشعر المعتمِدين، ويصعّد آلياً عند تجاوز المهلة. والقرار النهائي يُحفظ مع حدثه في معاملة واحدة، ثم يُنفَّذ أثره بعده عبر
/// <see cref="IApprovalEffect"/> الخاص بالنوع (F2.2). فلم يبق للوحدات هنا إلا القرار من شاشة المستند نفسه.
/// </summary>
public interface IApprovalService
{
    /// <summary>قرار المستخدم الحالي على الطلب المفتوح لمستند معيّن (للشاشات التي تعرض المستند نفسه).</summary>
    Task<Result<DecisionResult>> DecideBySourceAsync(string type, Guid sourceId, ApprovalDecision decision, string? note, CancellationToken cancellationToken);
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
