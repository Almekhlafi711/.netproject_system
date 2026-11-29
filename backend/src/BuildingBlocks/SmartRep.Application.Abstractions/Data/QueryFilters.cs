namespace SmartRep.Application.Abstractions.Data;

/// <summary>
/// أسماء مرشحات الاستعلام العامة (EF Core 10 Named Query Filters).
/// تسمية المرشحات تسمح بتعطيل واحد منها فقط عند الحاجة، مثل فحص تكرار الرمز على مستوى الشركة
/// كلها مع الإبقاء على إخفاء المحذوف: <c>IgnoreQueryFilters([QueryFilters.DataScope])</c>.
/// </summary>
public static class QueryFilters
{
    /// <summary>يخفي السجلات المحذوفة منطقياً.</summary>
    public const string SoftDelete = "SoftDelete";

    /// <summary>يقصر النتائج على نطاق بيانات المستخدم الحالي (FR-36).</summary>
    public const string DataScope = "DataScope";
}
