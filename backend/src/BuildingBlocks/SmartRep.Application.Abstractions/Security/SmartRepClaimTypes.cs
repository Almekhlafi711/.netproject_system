namespace SmartRep.Application.Abstractions.Security;

/// <summary>
/// أسماء الـ Claims المخصصة داخل توكن الدخول. أسماء قصيرة لتصغير حجم التوكن
/// لأنه يُرسَل مع كل طلب من هاتف المندوب.
/// </summary>
public static class SmartRepClaimTypes
{
    public const string Permission = "perm";
    public const string ScopeLevel = "scope_lvl";
    public const string CompanyId = "company_id";
    public const string BranchId = "branch_id";
    public const string TeamId = "team_id";
    public const string WarehouseId = "warehouse_id";
    public const string DeviceId = "device_id";

    /// <summary>الاسم الكامل للعرض (في الأرشيف والرسائل) بدل اسم الدخول.</summary>
    public const string FullName = "full_name";

    /// <summary>
    /// بصمة أمان المستخدم. تتغير عند تغيير دوره أو حالته أو كلمة مروره،
    /// فتُرفض كل التوكنات القديمة فوراً (NFR-05).
    /// </summary>
    public const string SecurityStamp = "sstamp";

    /// <summary>
    /// نهاية صلاحية التوكن بما فيه من صلاحيات إضافية مؤقتة (ثوانٍ منذ 1970، UTC). يُرفض التوكن عندها بلا أي سماحية،
    /// فتسقط الصلاحية الإضافية المنتهية في لحظتها لا بعد سماحية اختلاف الساعات (ADR-0006).
    /// </summary>
    public const string PermissionsUntil = "perm_until";

    /// <summary>كلمة المرور مؤقتة لم تُغيَّر بعد: الخادم لا يسمح إلا بتغييرها (الوحدة 2، D4).</summary>
    public const string PasswordChangeRequired = "pwd_change";
}
