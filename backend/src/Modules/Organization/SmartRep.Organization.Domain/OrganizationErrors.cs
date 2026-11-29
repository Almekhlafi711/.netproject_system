using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Domain;

/// <summary>
/// كل أخطاء وحدة الهيكل التنظيمي في مكان واحد. الرمز ثابت تعتمد عليه الواجهات والاختبارات،
/// والرسالة عربية تُعرض للمستخدم كما هي.
/// </summary>
public static class OrganizationErrors
{
    public static readonly Error CompanyNotFound =
        Error.NotFound("Org.CompanyNotFound", "الشركة غير موجودة.");

    public static readonly Error BranchNotFound =
        Error.NotFound("Org.BranchNotFound", "الفرع غير موجود أو خارج نطاق صلاحياتك.");

    public static readonly Error TerritoryNotFound =
        Error.NotFound("Org.TerritoryNotFound", "المنطقة البيعية غير موجودة أو خارج نطاق صلاحياتك.");

    public static readonly Error TeamNotFound =
        Error.NotFound("Org.TeamNotFound", "الفريق غير موجود أو خارج نطاق صلاحياتك.");

    public static Error DuplicateCode(string entityName, string code) =>
        Error.Conflict("Org.DuplicateCode", $"الرمز «{code}» مستخدم مسبقاً لـ{entityName} آخر.");

    public static readonly Error BranchHasActiveChildren = Error.BusinessRule(
        "Org.BranchHasActiveChildren",
        "لا يمكن إيقاف الفرع لأنه يحتوي مناطق أو فرقاً نشطة. أوقفها أو انقلها أولاً.");

    public static readonly Error TerritoryNotInBranch = Error.BusinessRule(
        "Org.TerritoryNotInBranch",
        "المنطقة البيعية المختارة لا تتبع نفس فرع الفريق.");

    public static Error TeamHasMembers(int count) => Error.BusinessRule(
        "Org.TeamHasMembers", $"لا يمكن إيقاف الفريق وفيه {count} عضو نشط. انقلهم لفرق أخرى من شاشة توزيع الفرق أولاً.");

    public static readonly Error TerritoryHasTeams = Error.BusinessRule(
        "Org.TerritoryHasTeams", "لا يمكن إيقاف المنطقة وفرق نشطة تغطيها. غيّر منطقة تلك الفرق أولاً.");

    public static readonly Error AlreadyInactive =
        Error.Conflict("Org.AlreadyInactive", "السجل موقوف مسبقاً.");
}
