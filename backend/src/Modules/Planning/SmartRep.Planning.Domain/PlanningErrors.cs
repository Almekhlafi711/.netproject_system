using SmartRep.SharedKernel.Results;

namespace SmartRep.Planning.Domain;

/// <summary>أخطاء وحدة التخطيط (خطط السير FR-06 والأهداف FR-08).</summary>
public static class PlanningErrors
{
    public static readonly Error PlanNotFound = Error.NotFound("Planning.PlanNotFound", "خطة السير غير موجودة أو خارج نطاق صلاحياتك.");

    public static readonly Error TargetNotFound = Error.NotFound("Planning.TargetNotFound", "الهدف غير موجود أو خارج نطاق صلاحياتك.");

    public static readonly Error RepNotFound = Error.BusinessRule("Planning.RepNotFound", "المندوب غير موجود أو ليس مندوب مبيعات نشطاً ضمن نطاقك.");

    public static readonly Error NotEditable = Error.Conflict("Planning.NotEditable", "لا يمكن التعديل بعد رفع الخطة للاعتماد أو نشرها. تُعدَّل المسودة أو الخطة المعادة فقط.");

    public static readonly Error StopOutOfRange = Error.Validation("Planning.StopOutOfRange", "تاريخ إحدى الزيارات خارج فترة الخطة.");

    public static readonly Error DuplicateStop = Error.Validation("Planning.DuplicateStop", "العميل مكرر في نفس اليوم.");

    public static Error TooManyVisits(DateOnly day, int max) =>
        Error.BusinessRule("Planning.TooManyVisits", $"زيارات يوم {day:yyyy-MM-dd} تتجاوز الحد المسموح ({max} زيارة) في السياسات.");

    public static readonly Error CustomerNotAssigned = Error.BusinessRule(
        "Planning.CustomerNotAssigned", "بعض العملاء ليسوا مسندين لهذا المندوب أو موقوفون. الخطة تشمل عملاء المندوب النشطين فقط.");

    public static readonly Error EmptyPlan = Error.Validation("Planning.EmptyPlan", "أضف زيارة واحدة على الأقل قبل رفع الخطة.");

    public static readonly Error OverlappingPlan = Error.Conflict("Planning.OverlappingPlan", "توجد خطة أخرى لنفس المندوب تغطي جزءاً من هذه الفترة.");

    public static readonly Error NotPending = Error.Conflict("Planning.NotPending", "الخطة ليست بانتظار الاعتماد.");

    public static readonly Error SelfApproval = Error.BusinessRule("BR-02.SelfApproval", "لا يعتمد المستخدم خطة أو هدفاً أعدّه بنفسه. يعتمده مستخدم آخر.");

    public static readonly Error ReasonRequired = Error.Validation("Planning.ReasonRequired", "سبب الإعادة للتعديل مطلوب.");

    public static readonly Error DuplicateTarget = Error.Conflict("Planning.DuplicateTarget", "للمندوب هدف مسجل لهذا الشهر. عدّله بدل إنشاء هدف جديد.");

    public static readonly Error TargetApproved = Error.Conflict("Planning.TargetApproved", "الهدف معتمد ولا يُعدَّل.");

    public static readonly Error InvalidMix = Error.Validation("Planning.InvalidMix", "مزيج المنتجات يحتاج سطراً واحداً على الأقل بفئات غير مكررة وقيم موجبة.");

    public static readonly Error NoCompany = Error.Forbidden("Planning.NoCompany", "حسابك غير مرتبط بشركة.");
}
