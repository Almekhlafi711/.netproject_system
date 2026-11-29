using SmartRep.SharedKernel.Domain;

namespace SmartRep.SharedKernel.Contracts;

// ============================================================================
// أحداث التكامل بين الوحدات (Integration Events): تُرفع من كيانات وحدة وتُحفظ في الـ Outbox ضمن معاملتها،
// ثم تلتقطها وحدات أخرى في الخلفية. محرك الربحية (FR-24) يحمّل كل عملية بتكاليفها من هذه الأحداث
// دون أن يقرأ جداول المبيعات أو الميدان، ودون أن يؤخر رد المندوب (NFR-02).
// تُعرَّف هنا في النواة المشتركة لأنها «لغة» تتفق عليها الوحدات، لا تفاصيل داخل إحداها.
// ============================================================================

/// <summary>سطر بيع كما يحتاجه تحليل الربحية: الإجمالي قبل الخصم، والخصم، والصافي بلا ضريبة، والتكلفة المثبّتة (BR-15).</summary>
public sealed record SaleLineFact(Guid ProductId, string ProductName, string Category, decimal Quantity, decimal Gross, decimal Discount, decimal Net, decimal Cost);

/// <summary>رُحّلت فاتورة برقم رسمي (مباشرة أو بعد اعتماد).</summary>
public sealed record InvoicePostedEvent(
    Guid InvoiceId,
    string Number,
    Guid CompanyId,
    Guid BranchId,
    Guid? TeamId,
    Guid RepId,
    string RepName,
    Guid CustomerId,
    string CustomerName,
    DateOnly Date,
    bool IsCredit,
    int TermDays,
    decimal Total,
    Guid? VisitId,
    Guid? TripId,
    IReadOnlyList<SaleLineFact> Lines) : DomainEvent;

/// <summary>رُحّل مرتجع: يُعكس الإيراد والتكلفة بالقيم الأصلية لسطر الفاتورة (BR-15).</summary>
public sealed record ReturnPostedEvent(
    Guid ReturnId,
    string Number,
    Guid InvoiceId,
    string InvoiceNumber,
    Guid CompanyId,
    Guid BranchId,
    Guid? TeamId,
    Guid RepId,
    string RepName,
    Guid CustomerId,
    string CustomerName,
    DateOnly Date,
    IReadOnlyList<SaleLineFact> Lines) : DomainEvent;

/// <summary>زيارة كما تحتاجها الربحية: العميل ومدتها الفعلية.</summary>
public sealed record VisitFact(Guid VisitId, Guid CustomerId, string CustomerName, int DurationMinutes);

/// <summary>أُقفلت رحلة يومية: المسافة من نقاط التتبع (BR-12) وزياراتها، فتُحمَّل تكاليفها الميدانية الفعلية.</summary>
public sealed record TripClosedEvent(
    Guid TripId,
    Guid CompanyId,
    Guid BranchId,
    Guid? TeamId,
    Guid RepId,
    string RepName,
    DateOnly Date,
    double DistanceKm,
    IReadOnlyList<VisitFact> Visits) : DomainEvent;

/// <summary>
/// صدر إشعار دائن على فاتورة مرحّلة (UC-13، BR-07): تصحيح مالي لا يعيد بضاعة (خطأ سعر، خصم متفق عليه لم يُطبَّق، تسوية تجارية).
/// NetAmount بلا ضريبة: ما يُخفَّض من صافي مبيعات الفاتورة في الربحية.
/// </summary>
public sealed record CreditNoteIssuedEvent(
    Guid CreditNoteId,
    string Number,
    Guid InvoiceId,
    string InvoiceNumber,
    Guid CompanyId,
    DateOnly Date,
    decimal Amount,
    decimal NetAmount,
    string Reason) : DomainEvent;
