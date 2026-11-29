using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Domain;

/// <summary>أخطاء وحدة التتبع الميداني (FR-17..22).</summary>
public static class FieldErrors
{
    public static readonly Error TripNotFound = Error.NotFound("Field.TripNotFound", "الرحلة غير موجودة أو خارج نطاق صلاحياتك.");

    public static readonly Error NoOpenTrip = Error.BusinessRule("BR-10.NoOpenTrip", "لا توجد رحلة مفتوحة. ابدأ رحلة اليوم أولاً، فلا تُسجَّل أي عملية ميدانية خارج رحلة مفتوحة.");

    public static readonly Error TripAlreadyOpen = Error.Conflict("Field.TripAlreadyOpen", "لديك رحلة مفتوحة بالفعل.");

    public static readonly Error TripClosed = Error.Conflict("Field.TripClosed", "الرحلة مقفلة.");

    public static readonly Error OpenVisitExists = Error.BusinessRule("BR-10.OpenVisit", "لديك زيارة مفتوحة. سجّل الانصراف منها أولاً.");

    public static readonly Error VisitNotFound = Error.NotFound("Field.VisitNotFound", "الزيارة غير موجودة أو خارج نطاق صلاحياتك.");

    public static readonly Error VisitAlreadyClosed = Error.Conflict("Field.VisitClosed", "الزيارة منتهية.");

    public static readonly Error CustomerNotAssigned = Error.BusinessRule("Field.CustomerNotAssigned", "العميل غير مسند إليك أو موقوف.");

    public static readonly Error CustomerHasNoLocation = Error.BusinessRule("Field.CustomerNoLocation", "العميل بلا موقع مسجل، فلا يمكن التحقق الجغرافي من الزيارة. اطلب من المشرف تحديد موقعه.");

    public static readonly Error OutsideGeofenceReasonRequired = Error.BusinessRule(
        "BR-11.ReasonRequired", "أنت خارج النطاق الجغرافي للعميل. اذكر سبباً لتُسجَّل الزيارة استثناءً يراه المشرف.");

    public static readonly Error InvalidLocation = Error.Validation("Field.InvalidLocation", "إحداثيات الموقع غير صالحة.");

    public static readonly Error AlertNotFound = Error.NotFound("Field.AlertNotFound", "التنبيه غير موجود.");

    public static readonly Error NotARep = Error.Forbidden("Field.NotARep", "الرحلات الميدانية للمناديب فقط.");

    // ---------- المصروفات والإغلاق والعهد (FR-14، FR-16) ----------
    public static readonly Error InvalidAmount = Error.Validation("Field.InvalidAmount", "المبلغ غير صالح.");

    public static readonly Error InvalidStatus = Error.Conflict("Field.InvalidStatus", "لا يمكن تنفيذ العملية في حالة المستند الحالية.");

    public static Error ExpenseAttachmentRequired(decimal limit) => Error.BusinessRule(
        "FR-14.ExpenseDocument", $"المصروف فوق {limit:N0} ر.ي يحتاج اعتماداً، فأرفق صورة المستند (الإيصال أو الفاتورة).");

    public static readonly Error ExpenseNotFound = Error.NotFound("Field.ExpenseNotFound", "المصروف غير موجود أو خارج نطاقك.");

    public static readonly Error ClosingNotFound = Error.NotFound("Field.ClosingNotFound", "الإغلاق غير موجود أو خارج نطاقك.");

    public static Error PendingOperations(int count) => Error.BusinessRule(
        "UC-19.PendingOperations", $"لديك {count} عملية معلّقة (فاتورة أو مرتجع أو مصروف بانتظار الاعتماد). لا يُقفل اليوم حتى تُحسم.");

    public static readonly Error ClosingCashRequired = Error.BusinessRule(
        "UC-19.CashRequired", "لديك تحصيل نقدي اليوم: أدخل النقد الفعلي من شاشة الإغلاق اليومي ليُطابَق بالمتوقع.");

    public static readonly Error ClosingAlreadyPending = Error.Conflict("UC-19.AlreadyPending", "إغلاقك بانتظار اعتماد المشرف.");

    public static readonly Error CustodyNotFound = Error.NotFound("Field.CustodyNotFound", "العهدة غير موجودة أو خارج نطاقك.");

    public static readonly Error CustodyHolderInvalid = Error.Validation("Field.CustodyHolder", "صاحب العهدة يجب أن يكون مندوباً ضمن نطاقك.");

    public static Error InvalidFile(string name, string reason) => Error.Validation("Field.InvalidFile", $"الملف «{name}» مرفوض: {reason}");
}
