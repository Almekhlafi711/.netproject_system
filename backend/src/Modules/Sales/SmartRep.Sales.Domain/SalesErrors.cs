using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Domain;

/// <summary>
/// أخطاء وحدة المبيعات (الفواتير والتحصيل والمرتجعات والإشعارات الدائنة والذمم).
/// رموز قواعد العمل تحمل رقم القاعدة من الوثيقة (BR-05..BR-10) فتظهر للمستخدم وتُتتبَّع في المناقشة.
/// </summary>
public static class SalesErrors
{
    public static readonly Error InvoiceNotFound = Error.NotFound("Sales.InvoiceNotFound", "الفاتورة غير موجودة أو خارج نطاق صلاحياتك.");

    /// <summary>BR-07: التصحيح بإشعار دائن للفاتورة المرحّلة فقط.</summary>
    public static readonly Error CreditNoteNotPosted = Error.BusinessRule("BR-07.NotPosted", "الإشعار الدائن يصدر على فاتورة مرحّلة فقط؛ الفاتورة المعلّقة تُلغى أو تُرفض.");

    public static Error CreditNoteExceeds(decimal max) => Error.BusinessRule(
        "BR-07.CreditExceeds", $"المبلغ يتجاوز ما يمكن تصحيحه على الفاتورة: الحد {max:N0} (الإجمالي ناقص المرتجعات والإشعارات السابقة).");

    public static readonly Error ReceiptNotFound = Error.NotFound("Sales.ReceiptNotFound", "سند القبض غير موجود أو خارج نطاق صلاحياتك.");

    public static readonly Error ReturnNotFound = Error.NotFound("Sales.ReturnNotFound", "المرتجع غير موجود أو خارج نطاق صلاحياتك.");

    public static readonly Error CustomerNotFound = Error.NotFound("Sales.CustomerNotFound", "العميل غير موجود أو غير مسند إليك.");

    public static readonly Error CustomerInactive = Error.BusinessRule("Sales.CustomerInactive", "العميل موقوف، لا يُباع له.");

    public static Error CreditHold(string? reason) => Error.BusinessRule(
        "FR-31.CreditHold", $"البيع الآجل مجمَّد لهذا العميل بقرار معتمد{(string.IsNullOrWhiteSpace(reason) ? "" : $" ({reason})")}: البيع نقداً فقط.");

    public static readonly Error EmptyLines = Error.Validation("Sales.EmptyLines", "أضف صنفاً واحداً على الأقل بكمية أكبر من صفر.");

    public static readonly Error DuplicateLines = Error.Validation("Sales.DuplicateLines", "الصنف مكرر في الفاتورة؛ اجمع الكمية في سطر واحد.");

    public static readonly Error NoPriceList = Error.BusinessRule("Sales.NoPriceList", "لا توجد قائمة أسعار سارية للعميل ولا قائمة افتراضية.");

    public static Error NotPriced(string product) => Error.BusinessRule("Sales.NotPriced", $"الصنف «{product}» غير مسعّر في قائمة أسعار العميل.");

    public static Error BelowMinPrice(string product, decimal minPrice) => Error.BusinessRule(
        "BR-05.BelowMinPrice", $"سعر «{product}» بعد الخصم أقل من الحد الأدنى ({minPrice:N0}). خفّض الخصم.");

    /// <summary>
    /// D7.3: تعذّر الرصيد اللحظي من الـ ERP وآخر رصيد مسحوب أقدم من 24 ساعة (أو لا رصيد مسحوب): يُمنع الآجل ويبقى النقدي.
    /// </summary>
    public static Error CreditBalanceUnavailable(DateTime? lastPulledUtc) => Error.BusinessRule(
        "D7.3.CreditBalanceUnavailable",
        $"تعذّر الوصول إلى رصيد العميل في الـ ERP، و{(lastPulledUtc is { } at ? $"آخر رصيد سُحب له أقدم من 24 ساعة ({at:yyyy-MM-dd HH:mm} UTC)" : "لا رصيد مسحوب له")}: البيع الآجل موقوف لهذا العميل حتى يعود الاتصال، والبيع النقدي متاح.");

    /// <summary>F7.4: لحظة تنفيذ الاعتماد صار تعرّض العميل يتجاوز ما اعتُمد تجاوزه (حُدّث الحد أو رُحّلت عليه فواتير أخرى).</summary>
    public static Error CreditChangedSinceRequest(decimal excess, decimal approved) => Error.BusinessRule(
        "BR-06.CreditChangedSinceRequest",
        $"تغيّر الموقف الائتماني للعميل منذ طلب الاعتماد: التجاوز الآن {excess:N0} فوق الحد الائتماني، والمعتمَد {approved:N0} فقط. أعد البيع بعد مراجعة الحد.");

    public static Error InsufficientVanStock(string product, decimal available, decimal requested) => Error.BusinessRule(
        "BR-05.InsufficientVanStock", $"رصيد «{product}» في سيارتك {available:0.##} فقط، والمطلوب {requested:0.##}.");

    public static readonly Error NoOpenTrip = Error.BusinessRule("BR-10.NoOpenTrip", "لا تُسجَّل عملية ميدانية خارج رحلة مفتوحة. ابدأ رحلتك أولاً.");

    public static readonly Error NoOpenVisit = Error.BusinessRule(
        "BR-10.NoOpenVisit", "البيع والمرتجع داخل زيارة مفتوحة لنفس العميل. سجّل وصولك عند العميل أولاً.");

    public static readonly Error SelfApproval = Error.BusinessRule("BR-02.SelfApproval", "لا يعتمد المستخدم مستنداً أنشأه بنفسه.");

    /// <summary>F7.1: هوية المستند نفسها وصلت بمحتوى آخر أو من مستخدم آخر: لا يُعاد المستند الأول ولا يُنشأ ثانٍ.</summary>
    public static readonly Error DocumentIdReused = Error.BusinessRule(
        "Sales.DocumentIdReused", "معرّف المستند هذا استُعمل لمستند بمحتوى مختلف. ابدأ مستنداً جديداً بدل تعديل المرسَل.");

    public static readonly Error InvalidStatus = Error.Conflict("Sales.InvalidStatus", "لا يمكن تنفيذ العملية في حالة المستند الحالية.");

    public static readonly Error PostedImmutable = Error.BusinessRule(
        "BR-07.PostedImmutable", "الفاتورة المرحّلة لا تُعدَّل ولا تُلغى؛ يُصحَّح أثرها بمرتجع أو إشعار دائن.");

    public static readonly Error NotCreator = Error.Forbidden("Sales.NotCreator", "يلغي المستند من أنشأه فقط.");

    public static readonly Error ReasonRequired = Error.Validation("Sales.ReasonRequired", "السبب مطلوب.");

    // ----- التحصيل -----
    public static readonly Error AllocationMismatch = Error.BusinessRule(
        "BR-08.AllocationMismatch", "مجموع توزيع سند القبض على الفواتير يجب أن يساوي مبلغ السند بالضبط.");

    public static readonly Error AmountExceedsDebt = Error.BusinessRule("Sales.AmountExceedsDebt", "المبلغ يتجاوز إجمالي ذمة العميل المستحقة.");

    public static readonly Error AllocationExceedsInvoice = Error.BusinessRule("Sales.AllocationExceedsInvoice", "المبلغ الموزع على فاتورة يتجاوز رصيدها المتبقي.");

    public static readonly Error AllocationForeignInvoice = Error.Validation("Sales.AllocationForeignInvoice", "التوزيع على فواتير مرحّلة لنفس العميل فقط.");

    public static readonly Error InvalidAmount = Error.Validation("Sales.InvalidAmount", "المبلغ يجب أن يكون أكبر من صفر.");

    public static readonly Error NoDebt = Error.BusinessRule("Sales.NoDebt", "لا توجد ذمة مستحقة على العميل.");

    // ----- المرتجعات -----
    public static readonly Error ReturnWindowClosed = Error.BusinessRule("Sales.ReturnWindowClosed", "انتهت مدة السماح بالمرتجع لهذه الفاتورة.");

    public static Error ReturnExceedsSold(string product, decimal remaining) => Error.BusinessRule(
        "Sales.ReturnExceedsSold", $"المتبقي القابل للإرجاع من «{product}» هو {remaining:0.##} فقط (بعد المرتجعات السابقة والمعلّقة).");

    public static readonly Error ReturnProductNotOnInvoice = Error.Validation("Sales.ReturnProductNotOnInvoice", "الصنف المرتجع غير موجود في الفاتورة الأصلية.");
}
