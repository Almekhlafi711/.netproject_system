namespace SmartRep.Application.Abstractions.Security;

/// <summary>
/// مستوى نطاق البيانات للمستخدم (الجدول 3-1 في الوثيقة).
/// النطاق مرتبط بالمستخدم لا بالدور، لأن مستخدمَين بنفس الدور قد يختلف نطاقهما (القسم 3.9.1).
/// </summary>
public enum ScopeLevel
{
    /// <summary>لا يرى أي بيانات تجارية (مسؤول النظام ومسؤول التقنية، BR-03).</summary>
    None = 0,

    /// <summary>بياناته فقط (مندوب المبيعات).</summary>
    Own = 1,

    /// <summary>فريقه (المشرف الميداني).</summary>
    Team = 2,

    /// <summary>المستودع والمواقع المرتبطة به (أمين المستودع).</summary>
    Warehouse = 3,

    /// <summary>فرعه (مدير المبيعات).</summary>
    Branch = 4,

    /// <summary>الشركة كاملة (المدير العام والمدير المالي).</summary>
    Company = 5,
}

/// <summary>
/// نطاق بيانات المستخدم الحالي. يُقرأ من التوكن ويُطبَّق على مستوى الاستعلام نفسه
/// (FR-36 / NFR-06)، فلا تُجلب سجلات خارج النطاق ثم تُخفى في الواجهة.
/// </summary>
public sealed record DataScope(
    ScopeLevel Level,
    Guid? CompanyId,
    Guid? BranchId,
    Guid? TeamId,
    Guid? WarehouseId,
    Guid? UserId)
{
    /// <summary>نطاق فارغ للمستخدم غير المصادق أو المستخدم الإداري.</summary>
    public static readonly DataScope Empty = new(ScopeLevel.None, null, null, null, null, null);

    /// <summary>هل يسمح هذا النطاق برؤية بيانات الفرع المحدد؟</summary>
    public bool CanAccessBranch(Guid companyId, Guid branchId) => Level switch
    {
        ScopeLevel.Company => CompanyId == companyId,
        ScopeLevel.Branch => BranchId == branchId,

        // المشرف والمندوب وأمين المستودع يعملون داخل فرع واحد محدد في توكنهم
        ScopeLevel.Team or ScopeLevel.Own or ScopeLevel.Warehouse => BranchId == branchId,
        _ => false,
    };
}
