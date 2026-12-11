namespace SmartRep.Application.Abstractions.Auditing;

/// <summary>
/// من يُنسب إليه التغيير في سجل التدقيق حين لا يكون المستخدم الحالي منفّذه. المزامنة تكتب ما يملكه الـ ERP ولو شغّلها
/// مسؤول من الشاشة، فتُنسب إلى <see cref="ErpSync"/> بلا معرّف مستخدم. خدمة لكل نطاق: تُضبط عند بدء العمل في النطاق.
/// </summary>
public sealed class AuditActor
{
    /// <summary>مهمة خلفية أو تهيئة عند الإقلاع، بلا مستخدم.</summary>
    public const string System = "system";

    /// <summary>ما وصل من نظام الشركة بالمزامنة.</summary>
    public const string ErpSync = "system:erp-sync";

    /// <summary>تسوية فرق استلام آلياً ضمن حد التسامح (D5.4 المعدَّل).</summary>
    public const string AutoTolerance = "system:auto-tolerance";

    /// <summary>المنفّذ المفروض على النطاق، أو null فيُنسب التغيير إلى المستخدم الحالي.</summary>
    public string? Override { get; private set; }

    public void ActAs(string actor) => Override = actor;

    /// <summary>يعيد النسبة إلى المستخدم الحالي (بعد خطوة نفّذها النظام داخل طلب المستخدم).</summary>
    public void Clear() => Override = null;
}
