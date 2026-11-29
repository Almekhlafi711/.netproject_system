using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Domain;

public static class IdentityErrors
{
    /// <summary>
    /// رسالة واحدة لاسم المستخدم الخاطئ وكلمة المرور الخاطئة معاً،
    /// حتى لا يعرف المهاجم أي أسماء المستخدمين موجودة (User Enumeration).
    /// </summary>
    public static readonly Error InvalidCredentials =
        Error.Unauthorized("Auth.InvalidCredentials", "اسم المستخدم أو كلمة المرور غير صحيحة.");

    public static readonly Error LockedOut = Error.Unauthorized(
        "Auth.LockedOut", "تم قفل الحساب مؤقتاً بسبب تكرار المحاولات الفاشلة. حاول لاحقاً أو تواصل مع المسؤول.");

    public static readonly Error AccountDisabled =
        Error.Unauthorized("Auth.AccountDisabled", "الحساب موقوف. تواصل مع مسؤول النظام.");

    public static readonly Error DeviceBlocked =
        Error.Forbidden("Auth.DeviceBlocked", "هذا الجهاز محظور من الدخول. تواصل مع مسؤول النظام.");

    public static readonly Error DevicePendingApproval = Error.Forbidden(
        "Auth.DevicePendingApproval", "هذا الجهاز جديد وبانتظار اعتماد المسؤول قبل استخدامه.");

    public static readonly Error InvalidRefreshToken =
        Error.Unauthorized("Auth.InvalidRefreshToken", "انتهت الجلسة. يرجى تسجيل الدخول من جديد.");

    public static readonly Error SessionIdleTimeout =
        Error.Unauthorized("Auth.IdleTimeout", "انتهت الجلسة بسبب عدم النشاط. يرجى تسجيل الدخول من جديد.");

    public static readonly Error UserNotFound =
        Error.NotFound("Identity.UserNotFound", "المستخدم غير موجود.");

    public static readonly Error RoleNotFound =
        Error.NotFound("Identity.RoleNotFound", "الدور غير موجود.");

    public static Error DuplicateUserName(string userName) =>
        Error.Conflict("Identity.DuplicateUserName", $"اسم المستخدم «{userName}» مستخدم مسبقاً.");

    /// <summary>BR-03: منع منح صلاحية تجارية لمسؤول النظام أو مسؤول التقنية.</summary>
    public static readonly Error CommercialPermissionForAdmin = Error.BusinessRule(
        "BR-03.CommercialPermissionForAdmin",
        "لا يجوز الجمع بين دور إداري/تقني ودور تجاري لنفس المستخدم (BR-03).");

    /// <summary>FR-35: منع الجمع بين صلاحيات متعارضة.</summary>
    public static Error ConflictingPermissions(string first, string second) => Error.BusinessRule(
        "FR-35.ConflictingPermissions",
        $"لا يجوز منح الصلاحيتين المتعارضتين «{first}» و«{second}» لنفس المستخدم (فصل المهام).");

    public static readonly Error ScopeRequiresUnit = Error.Validation(
        "Identity.ScopeRequiresUnit", "مستوى النطاق المختار يتطلب تحديد الفرع/الفريق/المستودع المرتبط به.");

    public static Error PasswordRejected(string details) =>
        Error.Validation("Identity.PasswordRejected", details);

    // ---------- توزيع الفرق ----------
    public static readonly Error NotARep = Error.BusinessRule("Staffing.NotARep", "المستخدم ليس مندوب مبيعات نشطاً.");

    public static readonly Error NotASupervisor = Error.BusinessRule("Staffing.NotASupervisor", "المستخدم ليس مشرفاً ميدانياً نشطاً.");

    public static readonly Error TeamNotFound = Error.NotFound("Staffing.TeamNotFound", "الفريق غير موجود أو موقوف.");

    public static readonly Error TeamInOtherBranch = Error.BusinessRule(
        "Staffing.TeamInOtherBranch", "لا يُنقل مندوب أو مشرف إلى فريق في فرع آخر؛ النقل بين الفروع تغيير في نطاق المستخدم يجريه مسؤول النظام.");

    public static readonly Error BranchOutOfScope = Error.Forbidden(
        "Staffing.BranchOutOfScope", "هذا الفرع خارج نطاق صلاحياتك؛ يوزع كل مدير مبيعات فرق فرعه.");
}
