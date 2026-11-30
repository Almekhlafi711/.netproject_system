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

    // ---------- المزامنة من الـ ERP (ADR-0007): أسباب رفض سجل وارد، تظهر للمسؤول في سجل أخطاء المزامنة ----------
    public static Error CompanyCodeMismatch(string erpCode, string installedCode) => Error.BusinessRule(
        "Org.CompanyCodeMismatch",
        $"رمز الشركة في الـ ERP «{erpCode}» لا يطابق رمز التثبيت «{installedCode}» (Seed:CompanyCode)؛ لا تُربط المنصة بشركة أخرى.");

    public static readonly Error CompanyLinkedElsewhere = Error.BusinessRule(
        "Org.CompanyLinkedElsewhere", "الشركة مربوطة بسجل آخر في الـ ERP؛ لا تُستبدل بسجل مختلف.");

    public static Error InvalidBranchCode(string code) => Error.Validation(
        "Org.InvalidBranchCode", $"رمز الفرع «{code}» لا يصلح للترقيم الرسمي: حروف لاتينية وأرقام وشرطة فقط، حتى {CodeFormat.MaxLength} حرفاً.");

    public static readonly Error InvalidBranchName = Error.Validation(
        "Org.InvalidBranchName", "اسم الفرع مطلوب، حتى 150 حرفاً.");

    public static readonly Error InvalidCostCenter = Error.Validation(
        "Org.InvalidCostCenter", "رمز مركز التكلفة لا يتجاوز 30 حرفاً.");

    public static Error BranchLinkedElsewhere(string code) => Error.BusinessRule(
        "Org.BranchLinkedElsewhere", $"الفرع «{code}» مربوط بسجل آخر في الـ ERP؛ لا يُستبدل بسجل مختلف.");

    public static Error BranchCodeTaken(string code) => Error.BusinessRule(
        "Org.BranchCodeTaken", $"الرمز «{code}» لفرع آخر مربوط بسجل مختلف في الـ ERP؛ رمز الفرع يجب أن يكون فريداً.");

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
