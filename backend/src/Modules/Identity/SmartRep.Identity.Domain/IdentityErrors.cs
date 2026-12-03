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

    // ---------- صحة وحدة النطاق (S5): الفرع/الفريق/المستودع موجودة ونشطة وفي شركة المسؤول ومتوافقة ----------
    public static readonly Error ScopeUnitWithoutBranch = Error.BusinessRule(
        "Identity.ScopeUnitWithoutBranch", "الفريق والمستودع يتبعان فرعاً؛ حدّد فرع المستخدم معهما.");

    public static readonly Error ScopeBranchNotFound = Error.BusinessRule(
        "Identity.ScopeBranchNotFound", "الفرع المختار غير موجود في شركتك.");

    public static Error ScopeBranchInactive(string branch) => Error.BusinessRule(
        "Identity.ScopeBranchInactive", $"الفرع «{branch}» موقوف؛ لا يُسند إليه مستخدم. اختر فرعاً نشطاً.");

    public static readonly Error ScopeTeamNotFound = Error.BusinessRule(
        "Identity.ScopeTeamNotFound", "الفريق المختار غير موجود في شركتك.");

    public static Error ScopeTeamInactive(string team) => Error.BusinessRule(
        "Identity.ScopeTeamInactive", $"الفريق «{team}» موقوف؛ لا يُسند إليه مستخدم. اختر فريقاً نشطاً.");

    public static Error ScopeTeamInOtherBranch(string team) => Error.BusinessRule(
        "Identity.ScopeTeamInOtherBranch", $"الفريق «{team}» تابع لفرع آخر غير فرع المستخدم المختار.");

    public static readonly Error ScopeWarehouseNotFound = Error.BusinessRule(
        "Identity.ScopeWarehouseNotFound", "المستودع المختار غير موجود في شركتك.");

    public static Error ScopeWarehouseInactive(string warehouse) => Error.BusinessRule(
        "Identity.ScopeWarehouseInactive", $"المستودع «{warehouse}» موقوف؛ لا يُسند إليه مستخدم. اختر مستودعاً نشطاً.");

    public static Error ScopeWarehouseInOtherBranch(string warehouse) => Error.BusinessRule(
        "Identity.ScopeWarehouseInOtherBranch", $"المستودع «{warehouse}» تابع لفرع آخر غير فرع المستخدم المختار.");

    /// <summary>تعذّر حفظ أدوار المستخدم أو نطاقه؛ لم يُحفظ شيء من العملية (الإنشاء والتعديل كلٌّ في معاملة واحدة).</summary>
    public static Error AccessNotSaved(string details) => Error.Failure(
        "Identity.AccessNotSaved", $"تعذّر حفظ أدوار المستخدم أو نطاقه، ولم يُحفظ شيء من العملية. {details}".TrimEnd());

    public static Error PasswordRejected(string details) =>
        Error.Validation("Identity.PasswordRejected", details);

    // ---------- الصلاحيات الإضافية (ADR-0006) ----------
    public static Error UnknownPermission(string permission) =>
        Error.Validation("Identity.UnknownPermission", $"صلاحية غير معروفة: {permission}");

    public static readonly Error GrantNotFound = Error.NotFound("Identity.GrantNotFound", "الصلاحية الإضافية غير موجودة.");

    public static readonly Error GrantReasonRequired = Error.Validation(
        "Identity.GrantReasonRequired", "سبب منح الصلاحية الإضافية مطلوب (من 5 إلى 300 حرف).");

    public static readonly Error RevokeReasonRequired = Error.Validation(
        "Identity.RevokeReasonRequired", "سبب سحب الصلاحية الإضافية مطلوب (من 5 إلى 300 حرف).");

    public static readonly Error GrantExpiryInPast = Error.Validation(
        "Identity.GrantExpiryInPast", "نهاية مدة الصلاحية يجب أن تكون في المستقبل.");

    public static readonly Error SelfGrant = Error.BusinessRule(
        "Identity.SelfGrant", "لا يمنح أحدٌ نفسه صلاحية إضافية؛ يمنحها له مانح آخر.");

    public static Error NotGrantable(string permission) => Error.BusinessRule(
        "Identity.NotGrantable", $"الصلاحية «{permission}» من صلاحيات التحكم في الوصول، فلا تُمنح إضافياً وتبقى لأدوارها الأساسية.");

    public static Error AlreadyInRole(string permission) => Error.BusinessRule(
        "Identity.AlreadyInRole", $"الصلاحية «{permission}» ضمن صلاحيات وظيفة الموظف الأساسية أصلاً.");

    public static Error AlreadyGranted(string permission) => Error.Conflict(
        "Identity.AlreadyGranted", $"للموظف صلاحية إضافية سارية «{permission}»؛ اسحبها أولاً إن أردت تغيير مدتها أو سببها.");

    /// <summary>BR-03 على المنح الإضافي: لا صلاحية تجارية لمسؤول النظام أو مسؤول التقنية.</summary>
    public static readonly Error CommercialGrantForAdmin = Error.BusinessRule(
        "BR-03.CommercialGrantForAdmin", "لا تُمنح صلاحية تجارية لمسؤول النظام أو مسؤول التقنية (BR-03).");

    public static readonly Error GrantNotActive =Error.BusinessRule(
        "Identity.GrantNotActive", "الصلاحية الإضافية مسحوبة أو منتهية المدة.");

    public static readonly Error GranteeInactive = Error.BusinessRule(
        "Identity.GranteeInactive", "حساب الموظف موقوف؛ لا تُمنح صلاحيات لحساب موقوف.");

    public static readonly Error GrantsConflictWithRoles = Error.BusinessRule(
        "Identity.GrantsConflictWithRoles",
        "للمستخدم صلاحيات إضافية سارية تخالف فصل المهام مع الأدوار الجديدة؛ اسحبها أولاً ثم غيّر الأدوار.");

    // ---------- توزيع الفرق ----------
    public static readonly Error NotARep = Error.BusinessRule("Staffing.NotARep", "المستخدم ليس مندوب مبيعات نشطاً.");

    public static readonly Error NotASupervisor = Error.BusinessRule("Staffing.NotASupervisor", "المستخدم ليس مشرفاً ميدانياً نشطاً.");

    public static readonly Error TeamNotFound = Error.NotFound("Staffing.TeamNotFound", "الفريق غير موجود أو موقوف.");

    public static readonly Error TeamInOtherBranch = Error.BusinessRule(
        "Staffing.TeamInOtherBranch", "لا يُنقل مندوب أو مشرف إلى فريق في فرع آخر؛ النقل بين الفروع تغيير في نطاق المستخدم يجريه مسؤول النظام.");

    public static readonly Error BranchOutOfScope = Error.Forbidden(
        "Staffing.BranchOutOfScope", "هذا الفرع خارج نطاق صلاحياتك؛ يوزع كل مدير مبيعات فرق فرعه.");
}
