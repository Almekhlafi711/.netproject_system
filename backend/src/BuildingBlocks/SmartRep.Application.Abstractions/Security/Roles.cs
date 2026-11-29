namespace SmartRep.Application.Abstractions.Security;

/// <summary>
/// الأدوار الوظيفية الثمانية المحددة في الوثيقة (الجدول 1-1 والجدول 3-1).
/// الدور مجرد «مجموعة صلاحيات» افتراضية، والتحقق الفعلي في الكود يكون على الصلاحية لا الدور،
/// حتى يمكن تخصيص صلاحيات أي دور مستقبلاً دون تعديل الكود.
/// </summary>
public static class Roles
{
    public const string SalesRep = "SalesRep";
    public const string FieldSupervisor = "FieldSupervisor";
    public const string SalesManager = "SalesManager";
    public const string FinanceManager = "FinanceManager";
    public const string WarehouseKeeper = "WarehouseKeeper";
    public const string GeneralManager = "GeneralManager";
    public const string SystemAdmin = "SystemAdmin";
    public const string ItAdmin = "ItAdmin";

    /// <summary>الاسم العربي لكل دور لعرضه في الواجهات.</summary>
    public static readonly IReadOnlyDictionary<string, string> ArabicNames = new Dictionary<string, string>
    {
        [SalesRep] = "مندوب المبيعات",
        [FieldSupervisor] = "المشرف الميداني",
        [SalesManager] = "مدير المبيعات",
        [FinanceManager] = "المدير المالي",
        [WarehouseKeeper] = "أمين المستودع",
        [GeneralManager] = "المدير العام",
        [SystemAdmin] = "مسؤول النظام",
        [ItAdmin] = "مسؤول تقنية المعلومات",
    };

    /// <summary>
    /// النطاق الافتراضي لكل دور عند إنشاء مستخدم جديد (الجدول 3-1).
    /// يمكن لمسؤول النظام تعديل نطاق أي مستخدم بعد ذلك.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, ScopeLevel> DefaultScope = new Dictionary<string, ScopeLevel>
    {
        [SalesRep] = ScopeLevel.Own,
        [FieldSupervisor] = ScopeLevel.Team,
        [SalesManager] = ScopeLevel.Branch,
        [FinanceManager] = ScopeLevel.Company,
        [WarehouseKeeper] = ScopeLevel.Warehouse,
        [GeneralManager] = ScopeLevel.Company,
        [SystemAdmin] = ScopeLevel.None,
        [ItAdmin] = ScopeLevel.None,
    };

    /// <summary>
    /// BR-03: الأدوار الإدارية والتقنية لا تملك أي صلاحية تجارية.
    /// يُستخدم هذا التصنيف في منع إسناد صلاحية تجارية لها.
    /// </summary>
    public static readonly IReadOnlySet<string> NonCommercial = new HashSet<string> { SystemAdmin, ItAdmin };
}
