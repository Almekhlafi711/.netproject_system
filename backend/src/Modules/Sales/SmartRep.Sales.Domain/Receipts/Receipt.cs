using SmartRep.Sales.Domain.Invoices;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Domain.Receipts;

public enum PaymentMethod
{
    Cash = 0,
    Cheque = 1,
    BankTransfer = 2,
}

/// <summary>
/// سند القبض (FR-11، UC-11): مبلغ يسدده العميل، يُوزَّع على فواتيره المرحّلة،
/// ومجموع التوزيع يساوي مبلغ السند بالضبط (BR-08). يُرحَّل فوراً برقم رسمي ولا يُعدَّل بعدها.
/// السند النقدي يدخل نقدية عهدة المندوب (تُطابَق في الإغلاق اليومي).
/// </summary>
public sealed class Receipt : AuditableAggregateRoot
{
    private readonly List<ReceiptAllocation> _allocations = [];

    private Receipt(Guid id)
        : base(id)
    {
    }

    private Receipt()
    {
    }

    /// <summary>
    /// هوية المستند التجاري (F7.1): يولّدها الجهاز للسند وتبقى ثابتة مع كل إعادة، بقيد فريد (الشركة، المعرّف). السند
    /// التلقائي للفاتورة النقدية يأخذ معرّفه هو.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>بصمة محتوى السند كما أُرسل أول مرة. فارغة للسند التلقائي.</summary>
    public string? SourceHash { get; private set; }

    public string Number { get; private set; } = null!;

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TeamId { get; private set; }

    /// <summary>المحصِّل (المندوب).</summary>
    public Guid RepId { get; private set; }

    public string RepName { get; private set; } = null!;

    public Guid CustomerId { get; private set; }

    public string CustomerCode { get; private set; } = null!;

    public string CustomerName { get; private set; } = null!;

    public decimal Amount { get; private set; }

    /// <summary>طريقة الدفع.</summary>
    public PaymentMethod Method { get; private set; }

    /// <summary>رقم الشيك أو مرجع الحوالة.</summary>
    public string? Reference { get; private set; }

    /// <summary>تاريخ السند.</summary>
    public DateOnly ReceiptDate { get; private set; }

    /// <summary>وقت الاستلام (UTC).</summary>
    public DateTime ReceivedAtUtc { get; private set; }

    public Guid? VisitId { get; private set; }

    /// <summary>سند تلقائي لفاتورة نقدية (يُنشأ مع الفاتورة نفسها).</summary>
    public bool IsAutomatic { get; private set; }

    public string? Notes { get; private set; }

    public IReadOnlyCollection<ReceiptAllocation> Allocations => _allocations.AsReadOnly();

    public static Result<Receipt> Create(
        string number,
        CustomerSnapshot customer,
        SellerSnapshot collector,
        decimal amount,
        PaymentMethod method,
        string? reference,
        IReadOnlyList<(Invoice Invoice, decimal Amount)> allocations,
        DateOnly today,
        DateTime nowUtc,
        Guid? visitId,
        string? notes,
        bool automatic = false,
        DocumentIdentity? document = null)
    {
        amount = Money.Round(amount, Money.DisplayScale);
        if (amount <= 0)
        {
            return SalesErrors.InvalidAmount;
        }

        var lines = allocations.Where(a => a.Amount > 0).Select(a => (a.Invoice, Amount: Money.Round(a.Amount, Money.DisplayScale))).ToList();

        // BR-08: التوزيع يساوي المبلغ بالضبط، لا أقل ولا أكثر
        if (lines.Count == 0 || lines.Sum(a => a.Amount) != amount)
        {
            return SalesErrors.AllocationMismatch;
        }

        if (lines.Select(a => a.Invoice.Id).Distinct().Count() != lines.Count
            || lines.Any(a => a.Invoice.CustomerId != customer.Id || a.Invoice.Status != InvoiceStatus.Posted))
        {
            return SalesErrors.AllocationForeignInvoice;
        }

        if (lines.Any(a => a.Amount > a.Invoice.Balance))
        {
            return SalesErrors.AllocationExceedsInvoice;
        }

        var receipt = new Receipt(SequentialGuid.New())
        {
            Number = number,
            SourceHash = document?.SourceHash,
            CompanyId = customer.CompanyId,
            BranchId = customer.BranchId,
            TeamId = collector.TeamId,
            RepId = collector.RepId,
            RepName = collector.RepName,
            CustomerId = customer.Id,
            CustomerCode = customer.Code,
            CustomerName = customer.Name,
            Amount = amount,
            Method = method,
            Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim(),
            ReceiptDate = today,
            ReceivedAtUtc = nowUtc,
            VisitId = visitId,
            IsAutomatic = automatic,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
        };
        receipt.DocumentId = document?.Id ?? receipt.Id;

        foreach (var (invoice, allocated) in lines)
        {
            var applied = invoice.ApplyPayment(allocated);
            if (applied.IsFailure)
            {
                return applied.Error;
            }

            receipt._allocations.Add(new ReceiptAllocation(SequentialGuid.New(), receipt.Id, invoice.Id, invoice.Number!, allocated));
        }

        // تكلفة الائتمان الفعلية بمدة الدين الحقيقية تُحتسب في محرك الربحية (FR-24)
        receipt.Raise(CollectionFact(receipt, lines));
        return receipt;
    }

    /// <summary>حقيقة التحصيل للربحية: لكل فاتورة مبلغها وتاريخها وأجلها (يُبنى أيضاً للسندات السابقة عند الاحتساب الأولي).</summary>
    public static CollectionPostedEvent CollectionFact(Receipt receipt, IEnumerable<(Invoice Invoice, decimal Amount)> lines) => new(
        receipt.Id, receipt.Number, "Direct", receipt.CompanyId, receipt.ReceiptDate,
        lines.Select(a => new CollectionAllocationFact(
            a.Invoice.Id, a.Invoice.Number!, a.Invoice.InvoiceDate, a.Invoice.DueDate.DayNumber - a.Invoice.InvoiceDate.DayNumber,
            a.Invoice.Total, a.Amount, a.Invoice.PaymentType == PaymentType.Credit)).ToList());

    /// <summary>
    /// توزيع تلقائي على الفواتير الأقدم استحقاقاً أولاً (FIFO) — الاقتراح الافتراضي في شاشة التحصيل.
    /// </summary>
    public static IReadOnlyList<(Invoice Invoice, decimal Amount)> AutoAllocate(IEnumerable<Invoice> openInvoices, decimal amount)
    {
        var result = new List<(Invoice, decimal)>();
        var remaining = amount;
        foreach (var invoice in openInvoices.Where(i => i.Balance > 0).OrderBy(i => i.DueDate).ThenBy(i => i.InvoiceDate).ThenBy(i => i.Number))
        {
            if (remaining <= 0)
            {
                break;
            }

            var take = Math.Min(remaining, invoice.Balance);
            result.Add((invoice, take));
            remaining -= take;
        }

        return result;
    }
}

/// <summary>توزيع جزء من السند على فاتورة.</summary>
public sealed class ReceiptAllocation : Entity
{
    internal ReceiptAllocation(Guid id, Guid receiptId, Guid invoiceId, string invoiceNumber, decimal amount)
        : base(id)
    {
        ReceiptId = receiptId;
        InvoiceId = invoiceId;
        InvoiceNumber = invoiceNumber;
        Amount = amount;
    }

    private ReceiptAllocation()
    {
    }

    public Guid ReceiptId { get; private set; }

    public Guid InvoiceId { get; private set; }

    public string InvoiceNumber { get; private set; } = null!;

    public decimal Amount { get; private set; }
}
