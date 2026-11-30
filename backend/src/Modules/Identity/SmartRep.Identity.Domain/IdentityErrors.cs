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

    public static readonly Error GrantNotActive = Error.BusinessRule(
        "Identity.GrantNotActive", "الصلاحية الإضافية مسحوبة أو منتهية المدة.");

    public static readonly Error GranteeInactive = Error.BusinessRule(
        "Identity.GranteeInactive", "حساب الموظف موقوف؛ لا تُمنح صلاحيات لحساب موقوف.");

    public static readonly Error GrantsConflictWithRoles = Error.BusinessRule(
        "Identity.GrantsConflictWithRoles",
        "للمستخدم صلاحيات إضافية سارية تخالف فصل المهام مع الأدوار الجديدة؛ اسحبها أولاً ثم غيّر الأدوار.");

    // ---------- مندوبو المبيعات من الـ ERP (ADR-0007، الوحدة 2) ----------
    public static Error InvalidSalespersonCode(string code) => Error.Validation(
        "Identity.InvalidSalespersonCode", $"رمز المندوب «{code}» غير صالح (مطلوب، حتى 30 حرفاً).");

    public static readonly Error InvalidSalespersonName = Error.Validation(
        "Identity.InvalidSalespersonName", "اسم المندوب مطلوب، حتى 150 حرفاً.");

    public static Error SalespersonLinkedElsewhere(string code) => Error.BusinessRule(
        "Identity.SalespersonLinkedElsewhere", $"المندوب «{code}» مربوط بسجل آخر في الـ ERP؛ لا يُستبدل بسجل مختلف.");

    public static Error UnknownSalespersonBranch(string branchCode) => Error.BusinessRule(
        "Identity.UnknownSalespersonBranch", $"فرع المندوب «{branchCode}» غير موجود في المنصة؛ زامن الفروع من الـ ERP أولاً.");

    public static readonly Error SalespersonNotFound = Error.NotFound(
        "Identity.SalespersonNotFound", "مندوب الـ ERP غير موجود.");

    public static Error SalespersonInactive(string code) => Error.BusinessRule(
        "Identity.SalespersonInactive", $"المندوب «{code}» موقوف في الـ ERP؛ لا يُربط به حساب.");

    public static Error SalespersonAlreadyLinked(string code) => Error.Conflict(
        "Identity.SalespersonAlreadyLinked", $"المندوب «{code}» مربوط بحساب آخر؛ لكل مندوب في الـ ERP حساب واحد.");

    public static readonly Error SalespersonRequired = Error.Validation(
        "Identity.SalespersonRequired", "حساب مندوب المبيعات يُربط بمندوب من الـ ERP: اختر المندوب.");

    public static readonly Error SalespersonOnlyForReps = Error.Validation(
        "Identity.SalespersonOnlyForReps", "الربط بمندوب الـ ERP لحسابات مندوبي المبيعات فقط.");

    public static readonly Error RepBranchFollowsErp = Error.BusinessRule(
        "Identity.RepBranchFollowsErp", "فرع المندوب يتبع فرعه في الـ ERP، فلا يُغيَّر من المنصة.");

    // ---------- التشديد الأمني (D4) ----------
    public static readonly Error CannotChangeOwnAccess = Error.BusinessRule(
        "Identity.CannotChangeOwnAccess", "لا يغيّر أحد أدواره أو نطاقه بنفسه؛ يغيّرها له مسؤول آخر.");

    public static readonly Error CannotResetOwnPassword = Error.BusinessRule(
        "Identity.CannotResetOwnPassword", "لا تُعاد كلمة مرورك من شاشة الإدارة؛ غيّرها من حسابك بإدخال الحالية.");

    public static readonly Error ScopeBranchInvalid = Error.BusinessRule(
        "Identity.ScopeBranchInvalid", "الفرع المختار غير موجود في شركتك أو موقوف.");

    public static readonly Error ScopeTeamInvalid = Error.BusinessRule(
        "Identity.ScopeTeamInvalid", "الفريق المختار غير موجود أو موقوف أو لا يتبع الفرع المختار.");

    public static readonly Error ScopeWarehouseInvalid = Error.BusinessRule(
        "Identity.ScopeWarehouseInvalid", "المستودع المختار غير موجود في شركتك أو لا يتبع الفرع المختار.");

    public static readonly Error BranchInactive = Error.BusinessRule(
        "Staffing.BranchInactive", "الفرع موقوف في الـ ERP؛ لا يُنقل إليه مندوب ولا يُكلَّف فيه مشرف.");

    public static readonly Error PasswordChangeRequired = Error.Forbidden(
        "Auth.PasswordChangeRequired", "غيّر كلمة المرور المؤقتة أولاً؛ لا يُسمح بغير ذلك قبل تغييرها.");

    // ---------- توزيع الفرق ----------
    public static readonly Error NotARep = Error.BusinessRule("Staffing.NotARep", "المستخدم ليس مندوب مبيعات نشطاً.");

    public static readonly Error NotASupervisor = Error.BusinessRule("Staffing.NotASupervisor", "المستخدم ليس مشرفاً ميدانياً نشطاً.");

    public static readonly Error TeamNotFound = Error.NotFound("Staffing.TeamNotFound", "الفريق غير موجود أو موقوف.");

    public static readonly Error TeamInOtherBranch = Error.BusinessRule(
        "Staffing.TeamInOtherBranch", "لا يُنقل مندوب أو مشرف إلى فريق في فرع آخر؛ النقل بين الفروع تغيير في نطاق المستخدم يجريه مسؤول النظام.");

    public static readonly Error BranchOutOfScope = Error.Forbidden(
        "Staffing.BranchOutOfScope", "هذا الفرع خارج نطاق صلاحياتك؛ يوزع كل مدير مبيعات فرق فرعه.");
}
