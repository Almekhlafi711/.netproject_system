namespace SmartRep.Application.Abstractions.Integration;

/// <summary>
/// سجل وارد من نظام شركة بصيغة عقد التكامل v1 (ADR-0004). لكل نوع بيانات سجل يرث هذا الأساس (مثل فرع أو صنف أو عميل)
/// ويُعرَّف هنا في الأساسات المشتركة، لأن وحدة التكامل تجلبه والوحدة المالكة تطبّقه، ولا تعرف إحداهما الأخرى.
/// </summary>
public abstract record ExternalRecord
{
    /// <summary>معرّف السجل الثابت في نظام الشركة.</summary>
    public required string ExternalId { get; init; }

    /// <summary>السجل المعطّل هناك يُعطَّل عندنا ولا يُحذف (لا يُباع لعميل معطّل، ويبقى تاريخه).</summary>
    public bool IsActive { get; init; } = true;

    /// <summary>وقت آخر تعديل في نظام الشركة (UTC): أساس المزامنة التزايدية وترتيب النسخ.</summary>
    public DateTime ModifiedAtUtc { get; init; }
}
