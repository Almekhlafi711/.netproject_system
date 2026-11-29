using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Application.Abstractions.Directory;

/// <summary>
/// يوم المندوب في المبيعات كما يحتاجه الإغلاق اليومي (UC-19): ما باعه وما حصّله نقداً (المتوقع في يده)،
/// وما بقي معلّقاً من مستنداته (يمنع الإغلاق حتى يُحسم).
/// </summary>
public sealed record RepSalesDay(
    int Invoices,
    decimal SalesTotal,
    decimal CashSales,
    decimal CreditSales,
    decimal CashCollected,
    decimal OtherCollected,
    decimal ReturnsTotal,
    decimal Margin,
    int PendingDocuments);

/// <summary>مستند مرحّل في يوم عمل كما يُصدَّر لنظام ERP (BR-21): نوعه ورقمه ووقته وعميله وقيمته.</summary>
public sealed record ExportDocument(string Type, string Number, DateTime AtUtc, string? CustomerCode, decimal Amount);

/// <summary>عميل متأخر السداد: مندوبه، والمتأخر عليه، وأقدم استحقاق متأخر (لتوصية تجميد البيع الآجل).</summary>
public sealed record OverdueCustomer(Guid CustomerId, string CustomerName, Guid RepId, decimal Overdue, DateOnly OldestDue);

/// <summary>ذمة عميل: رصيده المفتوح، وما تجاوز استحقاقه منه، وآخر بيع له.</summary>
public sealed record CustomerBalance(decimal Balance, decimal Overdue, DateOnly? LastSale);

/// <summary>محقق مندوب في فئة: صافي المبيعات بلا ضريبة والكمية.</summary>
public sealed record RepCategoryActual(Guid RepId, string Category, decimal NetSales, decimal Quantity);

/// <summary>دليل المبيعات للوحدات الأخرى (الإغلاق اليومي، والربحية، وقائمة العملاء). تنفّذه وحدة المبيعات.</summary>
public interface ISalesDirectory
{
    Task<RepSalesDay> GetRepDayAsync(Guid repId, DateOnly date, CancellationToken cancellationToken);

    /// <summary>
    /// حقائق الفواتير المرحّلة لشركة (بلا مرشح نطاق: يستدعيها الاحتساب الأولي للربحية في الخلفية) —
    /// بنفس شكل الحدث الذي يُرفع عند الترحيل، فيُحتسب التاريخ والحاضر بمحرك واحد.
    /// </summary>
    Task<IReadOnlyList<InvoicePostedEvent>> GetPostedInvoiceFactsAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>حقائق المرتجعات المرحّلة لشركة (للاحتساب الأولي).</summary>
    Task<IReadOnlyList<ReturnPostedEvent>> GetPostedReturnFactsAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>حقائق سندات القبض (لتكلفة الائتمان الفعلية بمدة الدين الحقيقية) للاحتساب الأولي.</summary>
    Task<IReadOnlyList<CollectionPostedEvent>> GetCollectionFactsAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>
    /// أرصدة عملاء بعينهم (تجميع واحد لصفحة القائمة). رصيد العميل كله لا حصة مندوب منه: المعرّفات تأتي من قائمة
    /// اجتازت نطاق المستخدم في وحدة العملاء.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, CustomerBalance>> GetBalancesAsync(IReadOnlyCollection<Guid> customerIds, DateOnly today, CancellationToken cancellationToken);

    /// <summary>مستندات فرع مرحّلة في يوم عمل (فواتير وسندات قبض ومرتجعات) للتصدير الدفعي إلى ERP (FR-42).</summary>
    Task<IReadOnlyList<ExportDocument>> GetDayDocumentsAsync(Guid companyId, Guid branchId, DateOnly date, CancellationToken cancellationToken);

    /// <summary>أيام العمل (ضمن مدى) التي فيها مستندات مرحّلة في الشركة: الأيام الخالية (العطل) لا تُعد ناقصة التصدير.</summary>
    Task<IReadOnlyList<DateOnly>> GetDocumentDaysAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>
    /// المحقق لكل مندوب في فترة حسب فئة المنتجات: صافي الفواتير المرحّلة بلا ضريبة (أساس الأهداف) والكمية، مطروحاً منه المرتجعات
    /// المرحّلة في الفترة على فواتيره بقيمتها الصافية الأصلية — فلا يُحتسب بيعٌ عاد — لمتابعة إنجاز الأهداف (FR-08).
    /// بلا مرشح نطاق: المستدعي يحدد المناديب من الأهداف التي يراها.
    /// </summary>
    Task<IReadOnlyList<RepCategoryActual>> GetRepCategoryActualsAsync(IReadOnlyCollection<Guid> repIds, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>فواتير الشركة المرحّلة التي عليها رصيد (لتحميل تكلفة التأخر يومياً؛ بلا مرشح نطاق).</summary>
    Task<IReadOnlyList<OpenCreditDocument>> GetOpenCreditDocumentsAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>العملاء المتأخرون في شركة (بلا مرشح نطاق: يستدعيه محرك التوصيات في الخلفية).</summary>
    Task<IReadOnlyList<OverdueCustomer>> GetOverdueCustomersAsync(Guid companyId, DateOnly today, CancellationToken cancellationToken);
}
