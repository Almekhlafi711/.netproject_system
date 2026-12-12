using SmartRep.Sales.Domain.Invoices;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Domain.Returns;

public enum ReturnStatus
{
    PendingApproval = 0,
    Posted = 1,
    Rejected = 2,
}

/// <summary>حالة البضاعة المرتجعة: السليمة تعود لمخزون السيارة، والتالفة تُعزل ولا تُباع.</summary>
public enum ItemCondition
{
    Sound = 0,
    Damaged = 1,
}

/// <summary>سطر مرتجع مطلوب: الصنف والكمية وحالتها.</summary>
public sealed record ReturnRequestLine(Guid ProductId, decimal Quantity, ItemCondition Condition);

/// <summary>
/// المرتجع (FR-12، UC-12): مرتبط بالفاتورة الأصلية، لا يتجاوز المتبقي من كل سطر، وضمن مدة السماح.
/// يُرفع للاعتماد؛ وعند اعتماده يُرحَّل برقم رسمي فيعود السليم لمخزون السيارة ويُعزل التالف، ويُخصم
/// من رصيد الفاتورة، وما زاد عن رصيدها يصدر به إشعار دائن. يُعكس أثره بالتكلفة الأصلية للسطر (BR-15).
/// </summary>
public sealed class SalesReturn : AuditableAggregateRoot
{
    private readonly List<ReturnLine> _lines = [];

    private SalesReturn(Guid id)
        : base(id)
    {
    }

    private SalesReturn()
    {
    }

    public string? Number { get; private set; }

    /// <summary>هوية المستند التجاري (F7.1): ثابتة مع كل إعادة لطلب المرتجع نفسه، بقيد فريد (الشركة، المعرّف).</summary>
    public Guid DocumentId { get; private set; }

    /// <summary>بصمة محتوى الطلب كما أُرسل أول مرة.</summary>
    public string? SourceHash { get; private set; }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TeamId { get; private set; }

    public Guid RepId { get; private set; }

    public string RepName { get; private set; } = null!;

    public Guid CustomerId { get; private set; }

    public string CustomerCode { get; private set; } = null!;

    public string CustomerName { get; private set; } = null!;

    public Guid InvoiceId { get; private set; }

    public string InvoiceNumber { get; private set; } = null!;

    public ReturnStatus Status { get; private set; }

    public string Reason { get; private set; } = null!;

    public DateTime RequestedAtUtc { get; private set; }

    public decimal Total { get; private set; }

    /// <summary>التكلفة الأصلية للكميات المرتجعة (تُعكس بها الربحية).</summary>
    public decimal CostAmount { get; private set; }

    /// <summary>ما خُصم من رصيد الفاتورة الأصلية.</summary>
    public decimal AppliedToInvoice { get; private set; }

    /// <summary>ما زاد عن رصيد الفاتورة فصدر به إشعار دائن.</summary>
    public decimal CreditNoteAmount { get; private set; }

    /// <summary>الإشعار الدائن الصادر عن المرتجع.</summary>
    public Guid? CreditNoteId { get; private set; }

    /// <summary>صاحب قرار اعتماد المرتجع.</summary>
    public Guid? DecidedById { get; private set; }

    public string? DecidedByName { get; private set; }

    public DateTime? DecidedAtUtc { get; private set; }

    public string? DecisionNote { get; private set; }

    public IReadOnlyCollection<ReturnLine> Lines => _lines.AsReadOnly();

    // pendingByProduct: الكميات في مرتجعات أخرى معلّقة لنفس الفاتورة (لا يُرتجع الصنف مرتين)
    public static Result<SalesReturn> Request(
        Invoice invoice,
        SellerSnapshot requester,
        IReadOnlyList<ReturnRequestLine> lines,
        string reason,
        IReadOnlyDictionary<Guid, decimal> pendingByProduct,
        int windowDays,
        DateOnly today,
        DateTime nowUtc,
        DocumentIdentity? document = null)
    {
        if (invoice.Status != InvoiceStatus.Posted)
        {
            return SalesErrors.InvalidStatus;
        }

        if (today.DayNumber - invoice.InvoiceDate.DayNumber > windowDays)
        {
            return SalesErrors.ReturnWindowClosed;
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return SalesErrors.ReasonRequired;
        }

        var valid = lines.Where(l => l.Quantity > 0).ToList();
        if (valid.Count == 0)
        {
            return SalesErrors.EmptyLines;
        }

        var ret = new SalesReturn(SequentialGuid.New())
        {
            SourceHash = document?.SourceHash,
            CompanyId = invoice.CompanyId,
            BranchId = invoice.BranchId,
            TeamId = requester.TeamId,
            RepId = requester.RepId,
            RepName = requester.RepName,
            CustomerId = invoice.CustomerId,
            CustomerCode = invoice.CustomerCode,
            CustomerName = invoice.CustomerName,
            InvoiceId = invoice.Id,
            InvoiceNumber = invoice.Number!,
            Status = ReturnStatus.PendingApproval,
            Reason = reason.Trim(),
            RequestedAtUtc = nowUtc,
        };
        ret.DocumentId = document?.Id ?? ret.Id;

        // نفس الصنف قد يأتي بسطرين (سليم وتالف)، فنقارن مجموع كمياته بالمتبقي
        foreach (var group in valid.GroupBy(l => l.ProductId))
        {
            var source = invoice.Lines.FirstOrDefault(l => l.ProductId == group.Key);
            if (source is null)
            {
                return SalesErrors.ReturnProductNotOnInvoice;
            }

            var remaining = source.Quantity - source.ReturnedQuantity - pendingByProduct.GetValueOrDefault(group.Key);
            if (group.Sum(l => l.Quantity) > remaining)
            {
                return SalesErrors.ReturnExceedsSold(source.ProductName, Math.Max(0, remaining));
            }

            foreach (var line in group)
            {
                ret._lines.Add(ReturnLine.From(ret.Id, source, line.Quantity, line.Condition));
            }
        }

        ret.Total = ret._lines.Sum(l => l.Amount);
        ret.CostAmount = ret._lines.Sum(l => l.CostAmount);
        return ret;
    }

    /// <summary>
    /// يطلب المرتجع اعتماده (BR-02: من غير طالبه): الطلب يُحفظ معه في معاملته، ويفتحه المحرك بعد الحفظ (F2.2b).
    /// </summary>
    public void RequestApproval(ApprovalRequestedEvent request)
    {
        if (Status != ReturnStatus.PendingApproval || !request.IsFor(ApprovalTypes.SalesReturn, Id))
        {
            throw new InvalidOperationException("لا يطلب الاعتماد إلا مرتجع بانتظاره، بطلب له.");
        }

        Raise(request);
    }

    /// <summary>
    /// الاعتماد والترحيل: المعتمِد ليس طالب المرتجع (BR-02). يُخصم من رصيد الفاتورة، ويُعاد ما يزيد كإشعار دائن.
    /// </summary>
    /// <summary>
    /// حقيقة المرتجع المرحّل للربحية: عكس الإيراد والتكلفة بالقيم الأصلية لسطر الفاتورة (BR-15)،
    /// الصافي بلا ضريبة بسعر البيع الفعلي. تُبنى عند الترحيل، وللمرتجعات السابقة عند الاحتساب الأولي.
    /// </summary>
    public ReturnPostedEvent PostedFact(Invoice invoice) => new(
        Id, Number ?? string.Empty, InvoiceId, InvoiceNumber, CompanyId, BranchId, TeamId, RepId, RepName, CustomerId, CustomerName,
        DateOnly.FromDateTime((DecidedAtUtc ?? RequestedAtUtc).AddHours(3)),
        _lines.Select(l =>
        {
            var source = invoice.Lines.First(x => x.ProductId == l.ProductId);
            var gross = Money.Round(l.Quantity * source.ListPrice, Money.DisplayScale);
            var net = Money.Round(l.Quantity * source.UnitPrice, Money.DisplayScale);
            return new SaleLineFact(l.ProductId, l.ProductName, source.Category, l.Quantity, gross, gross - net, net, l.CostAmount);
        }).ToList());

    public Result<decimal> Approve(Actor approver, string number, Invoice invoice, DateTime nowUtc, string? note)
    {
        if (Status != ReturnStatus.PendingApproval)
        {
            return SalesErrors.InvalidStatus;
        }

        if (approver.Id == RepId || approver.Id == CreatedBy)
        {
            return SalesErrors.SelfApproval;
        }

        var excess = invoice.ApplyReturn(_lines.GroupBy(l => l.ProductId).Select(g => (g.Key, g.Sum(l => l.Quantity))), Total);
        Number = number;
        Status = ReturnStatus.Posted;

        AppliedToInvoice = Total - excess;
        CreditNoteAmount = excess;
        DecidedById = approver.Id;
        DecidedByName = approver.Name;
        DecidedAtUtc = nowUtc;
        DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();

        // محرك الربحية يعكس إيراد المرتجع وتكلفته في الخلفية (FR-24)
        Raise(PostedFact(invoice));
        return excess;
    }

    public void LinkCreditNote(Guid creditNoteId) => CreditNoteId = creditNoteId;

    public Result Reject(Actor approver, string reason, DateTime nowUtc)
    {
        if (Status != ReturnStatus.PendingApproval)
        {
            return Result.Failure(SalesErrors.InvalidStatus);
        }

        if (approver.Id == RepId)
        {
            return Result.Failure(SalesErrors.SelfApproval);
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(SalesErrors.ReasonRequired);
        }

        Status = ReturnStatus.Rejected;
        DecidedById = approver.Id;
        DecidedByName = approver.Name;
        DecidedAtUtc = nowUtc;
        DecisionNote = reason.Trim();
        return Result.Success();
    }
}

/// <summary>سطر صنف مُرجع من فاتورة، بكميته وحالته.</summary>
public sealed class ReturnLine : Entity
{
    private ReturnLine(Guid id)
        : base(id)
    {
    }

    private ReturnLine()
    {
    }

    public Guid SalesReturnId { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductCode { get; private set; } = null!;

    public string ProductName { get; private set; } = null!;

    public string Unit { get; private set; } = null!;

    public decimal Quantity { get; private set; }

    /// <summary>حالة البضاعة المرتجعة: السليمة تعود للمخزون، والتالفة خسارة.</summary>
    public ItemCondition Condition { get; private set; }

    /// <summary>قيمة الوحدة كما بيعت (بعد الخصم وشاملة الضريبة).</summary>
    public decimal UnitPrice { get; private set; }

    public decimal Amount { get; private set; }

    /// <summary>تكلفة الوحدة الأصلية من سطر الفاتورة (BR-15)، لا التكلفة الحالية.</summary>
    public decimal UnitCost { get; private set; }

    public decimal CostAmount { get; private set; }

    internal static ReturnLine From(Guid returnId, InvoiceLine source, decimal quantity, ItemCondition condition)
    {
        var unit = source.UnitGross;
        return new ReturnLine(SequentialGuid.New())
        {
            SalesReturnId = returnId,
            ProductId = source.ProductId,
            ProductCode = source.ProductCode,
            ProductName = source.ProductName,
            Unit = source.Unit,
            Quantity = quantity,
            Condition = condition,
            UnitPrice = Money.Round(unit, Money.StorageScale),
            Amount = Money.Round(quantity * unit, Pricing.PricingEngine.AmountScale),
            UnitCost = source.UnitCost,
            CostAmount = Money.Round(quantity * source.UnitCost, Money.DisplayScale),
        };
    }
}

/// <summary>
/// الإشعار الدائن (FR-12): رصيد دائن للعميل حين تزيد قيمة المرتجع عن المتبقي على فاتورته (كأن تكون مسددة).
/// يُخفّض ذمة العميل الإجمالية، ويظهر في كشف حسابه.
/// </summary>
public sealed class CreditNote : AuditableAggregateRoot
{
    private CreditNote(Guid id)
        : base(id)
    {
    }

    private CreditNote()
    {
    }

    public string Number { get; private set; } = null!;

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TeamId { get; private set; }

    public Guid RepId { get; private set; }

    public Guid CustomerId { get; private set; }

    public string CustomerCode { get; private set; } = null!;

    public string CustomerName { get; private set; } = null!;

    public Guid InvoiceId { get; private set; }

    public string InvoiceNumber { get; private set; } = null!;

    /// <summary>المرتجع الذي صدر عنه الإشعار.</summary>
    public Guid? SalesReturnId { get; private set; }

    public decimal Amount { get; private set; }

    public string Reason { get; private set; } = null!;

    /// <summary>تاريخ الإشعار.</summary>
    public DateOnly NoteDate { get; private set; }

    /// <summary>وقت الإصدار (UTC).</summary>
    public DateTime IssuedAtUtc { get; private set; }

    /// <summary>ما خُصم من رصيد الفاتورة نفسها؛ الباقي (Amount − AppliedToInvoice) رصيد دائن قائم للعميل.</summary>
    public decimal AppliedToInvoice { get; private set; }

    /// <summary>اسم المصدِر.</summary>
    public string? IssuedByName { get; private set; }

    /// <summary>تصحيح مالي على الفاتورة (لا ناتج مرتجع بضاعة).</summary>
    public bool IsAdjustment => SalesReturnId is null;

    /// <summary>
    /// إشعار دائن على فاتورة مرحّلة (UC-13): يُخصم من رصيدها أولاً، والزائد رصيد دائن للعميل. يرفع حدثاً تحمّله الربحية
    /// (تخفيض صافي مبيعات الفاتورة) ويُصدَّر إلى ERP ضمن دفعة يومه.
    /// </summary>
    public static CreditNote ForInvoice(string number, Invoice invoice, decimal amount, string reason, Actor by, DateOnly today, DateTime nowUtc)
    {
        var applied = invoice.ApplyCredit(amount);
        var note = new CreditNote(SequentialGuid.New())
        {
            Number = number,
            CompanyId = invoice.CompanyId,
            BranchId = invoice.BranchId,
            TeamId = invoice.TeamId,
            RepId = invoice.RepId,
            CustomerId = invoice.CustomerId,
            CustomerCode = invoice.CustomerCode,
            CustomerName = invoice.CustomerName,
            InvoiceId = invoice.Id,
            InvoiceNumber = invoice.Number!,
            Amount = amount,
            AppliedToInvoice = applied,
            Reason = reason.Trim(),
            IssuedByName = by.Name,
            NoteDate = today,
            IssuedAtUtc = nowUtc,
        };

        // الجزء بلا ضريبة بنسبة ضريبة الفاتورة: هو ما يُخفَّض من صافي مبيعاتها في الربحية
        var net = invoice.Total == 0 ? amount : Math.Round(amount * invoice.NetAmount / invoice.Total, 2);
        note.Raise(new CreditNoteIssuedEvent(note.Id, number, invoice.Id, invoice.Number!, invoice.CompanyId, today, amount, net, note.Reason));
        return note;
    }

    public static CreditNote ForReturn(string number, SalesReturn ret, decimal amount, DateOnly today, DateTime nowUtc) => new(SequentialGuid.New())
    {
        Number = number,
        CompanyId = ret.CompanyId,
        BranchId = ret.BranchId,
        TeamId = ret.TeamId,
        RepId = ret.RepId,
        CustomerId = ret.CustomerId,
        CustomerCode = ret.CustomerCode,
        CustomerName = ret.CustomerName,
        InvoiceId = ret.InvoiceId,
        InvoiceNumber = ret.InvoiceNumber,
        SalesReturnId = ret.Id,
        Amount = amount,
        Reason = $"مرتجع {ret.Number} يزيد عن رصيد الفاتورة {ret.InvoiceNumber}",
        NoteDate = today,
        IssuedAtUtc = nowUtc,
    };
}
