using SmartRep.Distribution.Domain.Orders;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Domain.Operations;

// ============================================================================
// عمليات الشريك بعد الطلبية (FR-15): التحصيل، والمرتجع، والشحن، والحملات الترويجية.
// كل عملية تُرحَّل برقم رسمي وترفع حدثاً يحمّل تكلفتها على مركز ربحية الشريك (FR-26).
// ============================================================================

/// <summary>سند قبض من شريك موزَّع على طلبياته بمطابقة كاملة (BR-08)، والأقدم استحقاقاً أولاً افتراضياً.</summary>
public sealed class PartnerReceipt : AuditableAggregateRoot
{
    private readonly List<PartnerReceiptAllocation> _allocations = [];

    private PartnerReceipt(Guid id)
        : base(id)
    {
    }

    private PartnerReceipt()
    {
    }

    public string Number { get; private set; } = null!;

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid PartnerId { get; private set; }

    public string PartnerName { get; private set; } = null!;

    /// <summary>تاريخ استلام المبلغ.</summary>
    public DateOnly ReceiptDate { get; private set; }

    public decimal Amount { get; private set; }

    /// <summary>Cash أو Cheque أو BankTransfer.</summary>
    public string Method { get; private set; } = null!;

    public string? Reference { get; private set; }

    public string RecordedByName { get; private set; } = null!;

    public IReadOnlyCollection<PartnerReceiptAllocation> Allocations => _allocations.AsReadOnly();

    public static Result<PartnerReceipt> Create(
        string number, PartnerSnapshot partner, decimal amount, string method, string? reference,
        IReadOnlyList<(PartnerOrder Order, decimal Amount)> allocations, DateOnly date, Actor by)
    {
        amount = Money.Round(amount, Money.DisplayScale);
        if (amount <= 0)
        {
            return DistributionErrors.InvalidAmount;
        }

        var lines = allocations.Where(a => a.Amount > 0).ToList();
        if (lines.Count == 0 || lines.Sum(a => a.Amount) != amount)
        {
            return DistributionErrors.AllocationMismatch;
        }

        if (lines.Any(a => a.Order.PartnerId != partner.Id || a.Order.Status != PartnerOrderStatus.Posted)
            || lines.Select(a => a.Order.Id).Distinct().Count() != lines.Count)
        {
            return DistributionErrors.AllocationForeignOrder;
        }

        var receipt = new PartnerReceipt(SequentialGuid.New())
        {
            Number = number,
            CompanyId = partner.CompanyId,
            BranchId = partner.BranchId,
            PartnerId = partner.Id,
            PartnerName = partner.Name,
            ReceiptDate = date,
            Amount = amount,
            Method = method,
            Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim(),
            RecordedByName = by.Name,
        };

        foreach (var (order, allocated) in lines)
        {
            var applied = order.ApplyPayment(allocated);
            if (applied.IsFailure)
            {
                return applied.Error;
            }

            receipt._allocations.Add(new PartnerReceiptAllocation(SequentialGuid.New(), receipt.Id, order.Id, order.Number!, allocated));
        }

        receipt.Raise(CollectionFact(receipt, lines));
        return receipt;
    }

    public static CollectionPostedEvent CollectionFact(PartnerReceipt receipt, IEnumerable<(PartnerOrder Order, decimal Amount)> lines) => new(
        receipt.Id, receipt.Number, "Partner", receipt.CompanyId, receipt.ReceiptDate,
        lines.Select(a => new CollectionAllocationFact(a.Order.Id, a.Order.Number!, a.Order.OrderDate, a.Order.TermDays, a.Order.Total, a.Amount, a.Order.TermDays > 0)).ToList());

    /// <summary>التوزيع التلقائي على الطلبيات الأقدم استحقاقاً أولاً (FIFO).</summary>
    public static IReadOnlyList<(PartnerOrder Order, decimal Amount)> AutoAllocate(IEnumerable<PartnerOrder> open, decimal amount)
    {
        var result = new List<(PartnerOrder, decimal)>();
        var remaining = amount;
        foreach (var order in open.Where(o => o.Balance > 0).OrderBy(o => o.DueDate).ThenBy(o => o.Number))
        {
            if (remaining <= 0)
            {
                break;
            }

            var take = Math.Min(remaining, order.Balance);
            result.Add((order, take));
            remaining -= take;
        }

        return remaining > 0 ? [] : result;
    }
}

/// <summary>توزيع سند قبض الشريك على طلبياته المفتوحة (الأقدم استحقاقاً أولاً).</summary>
public sealed class PartnerReceiptAllocation : Entity
{
    internal PartnerReceiptAllocation(Guid id, Guid receiptId, Guid orderId, string orderNumber, decimal amount)
        : base(id)
    {
        ReceiptId = receiptId;
        OrderId = orderId;
        OrderNumber = orderNumber;
        Amount = amount;
    }

    private PartnerReceiptAllocation()
    {
    }

    public Guid ReceiptId { get; private set; }

    public Guid OrderId { get; private set; }

    /// <summary>رقم الطلبية التي سُدّد عليها المبلغ (نسخة للعرض).</summary>
    public string OrderNumber { get; private set; } = null!;

    public decimal Amount { get; private set; }
}

public sealed record PartnerReturnLineInput(Guid ProductId, decimal Quantity, bool Sound);

/// <summary>
/// مرتجع شريك مرتبط بطلبيته الأصلية (FR-12 للقناة): يُسعَّر بصافي الطلبية الأصلي (BR-15)، يُخفّض المستحق،
/// والسليم منه يعود للمستودع.
/// </summary>
public sealed class PartnerReturn : AuditableAggregateRoot
{
    private readonly List<PartnerReturnLine> _lines = [];

    private PartnerReturn(Guid id)
        : base(id)
    {
    }

    private PartnerReturn()
    {
    }

    public string Number { get; private set; } = null!;

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid PartnerId { get; private set; }

    public string PartnerName { get; private set; } = null!;

    public Guid OrderId { get; private set; }

    /// <summary>رقم الطلبية الأصلية (نسخة للعرض).</summary>
    public string OrderNumber { get; private set; } = null!;

    /// <summary>تاريخ المرتجع.</summary>
    public DateOnly ReturnDate { get; private set; }

    public string Reason { get; private set; } = null!;

    public decimal Net { get; private set; }

    public decimal Total { get; private set; }

    public decimal Cost { get; private set; }

    public string RecordedByName { get; private set; } = null!;

    public IReadOnlyCollection<PartnerReturnLine> Lines => _lines.AsReadOnly();

    public static Result<PartnerReturn> Create(string number, PartnerOrder order, IReadOnlyList<PartnerReturnLineInput> input, string reason, DateOnly date, Actor by)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return DistributionErrors.ReasonRequired;
        }

        var lines = input.Where(l => l.Quantity > 0).ToList();
        if (lines.Count == 0)
        {
            return DistributionErrors.EmptyLines;
        }

        var ret = new PartnerReturn(SequentialGuid.New())
        {
            Number = number,
            CompanyId = order.CompanyId,
            BranchId = order.BranchId,
            PartnerId = order.PartnerId,
            PartnerName = order.PartnerName,
            OrderId = order.Id,
            OrderNumber = order.Number!,
            ReturnDate = date,
            Reason = reason.Trim(),
            RecordedByName = by.Name,
        };

        foreach (var l in lines)
        {
            var source = order.Lines.FirstOrDefault(x => x.ProductId == l.ProductId);
            if (source is null)
            {
                return DistributionErrors.ReturnExceedsShipped;
            }

            ret._lines.Add(PartnerReturnLine.Create(ret.Id, source, l.Quantity, l.Sound));
        }

        ret.Net = ret._lines.Sum(x => x.Net);
        ret.Total = ret._lines.Sum(x => x.Total);
        ret.Cost = ret._lines.Sum(x => x.CostAmount);

        var applied = order.ApplyReturn(ret._lines.GroupBy(x => x.ProductId).Select(g => (g.Key, g.Sum(x => x.Quantity))), ret.Total);
        if (applied.IsFailure)
        {
            return applied.Error;
        }

        ret.Raise(ret.PostedFact(order));
        return ret;
    }

    public PartnerReturnPostedEvent PostedFact(PartnerOrder order) => new(
        Id, Number, OrderId, OrderNumber, CompanyId, BranchId, new PartnerFact(PartnerId, PartnerName, order.PartnerKind, order.TerritoryId), ReturnDate,
        _lines.Select(l =>
        {
            var source = order.Lines.First(x => x.ProductId == l.ProductId);
            var gross = Money.Round(l.Quantity * source.ListPrice, Money.DisplayScale);
            return new ChannelLineFact(l.ProductId, l.ProductName, source.Category, l.Quantity, gross, gross - l.Net, l.Net, l.CostAmount);
        }).ToList(),
        PartnerSnapshot.ParseTiers(order.IncentiveTiers));
}

/// <summary>سطر صنف مُرجع من طلبية شريك، مع حالته (سليم يعود للمخزون أو تالف).</summary>
public sealed class PartnerReturnLine : Entity
{
    private PartnerReturnLine(Guid id)
        : base(id)
    {
    }

    private PartnerReturnLine()
    {
    }

    public Guid ReturnId { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductCode { get; private set; } = null!;

    public string ProductName { get; private set; } = null!;

    public decimal Quantity { get; private set; }

    /// <summary>سليم يعود للمستودع، أو تالف لا يعود (يبقى أثره في الربحية).</summary>
    public bool Sound { get; private set; }

    public decimal Net { get; private set; }

    public decimal Total { get; private set; }

    public decimal UnitCost { get; private set; }

    public decimal CostAmount { get; private set; }

    internal static PartnerReturnLine Create(Guid returnId, PartnerOrderLine source, decimal quantity, bool sound) => new(SequentialGuid.New())
    {
        ReturnId = returnId,
        ProductId = source.ProductId,
        ProductCode = source.ProductCode,
        ProductName = source.ProductName,
        Quantity = quantity,
        Sound = sound,
        Net = Money.Round(source.UnitNet * quantity, 0),
        Total = Money.Round(source.UnitTotal * quantity, 0),
        UnitCost = source.UnitCost,
        CostAmount = Money.Round(source.UnitCost * quantity, Money.DisplayScale),
    };
}

/// <summary>شحنة نقل لطلبية أو أكثر لنفس الشريك: تكلفتها (النقل والتحميل والتفريغ) تُحمَّل على الطلبيات التي نقلتها.</summary>
public sealed class Shipment : AuditableAggregateRoot
{
    private Shipment(Guid id)
        : base(id)
    {
    }

    private Shipment()
    {
    }

    public string Number { get; private set; } = null!;

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid PartnerId { get; private set; }

    public string PartnerName { get; private set; } = null!;

    public string PartnerKind { get; private set; } = null!;

    public Guid? TerritoryId { get; private set; }

    /// <summary>تاريخ الشحن.</summary>
    public DateOnly ShipDate { get; private set; }

    /// <summary>الناقل أو شركة الشحن.</summary>
    public string Carrier { get; private set; } = null!;

    public decimal Cost { get; private set; }

    /// <summary>أرقام الطلبيات المنقولة ومعرّفاتها (مفصولة بفاصلة).</summary>
    public string OrderIds { get; private set; } = null!;

    /// <summary>أرقام الطلبيات المشحونة مفصولة بفواصل.</summary>
    public string OrderNumbers { get; private set; } = null!;

    public string? Notes { get; private set; }

    public string RecordedByName { get; private set; } = null!;

    public static Result<Shipment> Create(string number, IReadOnlyList<PartnerOrder> orders, DateOnly date, string carrier, decimal cost, string? notes, Actor by)
    {
        if (orders.Count == 0 || orders.Select(o => o.PartnerId).Distinct().Count() != 1 || orders.Any(o => o.Status != PartnerOrderStatus.Posted))
        {
            return DistributionErrors.ShipmentNeedsOrders;
        }

        if (cost <= 0)
        {
            return DistributionErrors.InvalidAmount;
        }

        var first = orders[0];
        var shipment = new Shipment(SequentialGuid.New())
        {
            Number = number,
            CompanyId = first.CompanyId,
            BranchId = first.BranchId,
            PartnerId = first.PartnerId,
            PartnerName = first.PartnerName,
            PartnerKind = first.PartnerKind,
            TerritoryId = first.TerritoryId,
            ShipDate = date,
            Carrier = carrier.Trim(),
            Cost = Money.Round(cost, 0),
            OrderIds = string.Join(',', orders.Select(o => o.Id)),
            OrderNumbers = string.Join("، ", orders.Select(o => o.Number)),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            RecordedByName = by.Name,
        };
        shipment.Raise(shipment.RecordedFact());
        return shipment;
    }

    public ShipmentRecordedEvent RecordedFact() => new(
        Id, Number, CompanyId, BranchId, new PartnerFact(PartnerId, PartnerName, PartnerKind, TerritoryId), ShipDate, Cost, Carrier,
        OrderIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToList());
}

/// <summary>حملة ترويجية في منطقة الشريك: تكلفتها تُوزَّع على أيام الحملة على مركز ربحيته.</summary>
public sealed class PromoCampaign : AuditableAggregateRoot
{
    private PromoCampaign(Guid id)
        : base(id)
    {
    }

    private PromoCampaign()
    {
    }

    public string Number { get; private set; } = null!;

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid PartnerId { get; private set; }

    public string PartnerName { get; private set; } = null!;

    public string PartnerKind { get; private set; } = null!;

    public Guid? TerritoryId { get; private set; }

    public string Name { get; private set; } = null!;

    /// <summary>أول يوم في الحملة.</summary>
    public DateOnly StartDate { get; private set; }

    /// <summary>آخر يوم في الحملة؛ تكلفتها تُوزَّع على أيامها في ربحية الشريك.</summary>
    public DateOnly EndDate { get; private set; }

    public decimal Cost { get; private set; }

    public string? Description { get; private set; }

    public string RecordedByName { get; private set; } = null!;

    public int Days => EndDate.DayNumber - StartDate.DayNumber + 1;

    public static Result<PromoCampaign> Create(string number, PartnerSnapshot partner, string name, DateOnly start, DateOnly end, decimal cost, string? description, Actor by)
    {
        if (end < start || end.DayNumber - start.DayNumber > 366)
        {
            return DistributionErrors.InvalidPeriod;
        }

        if (cost <= 0)
        {
            return DistributionErrors.InvalidAmount;
        }

        var campaign = new PromoCampaign(SequentialGuid.New())
        {
            Number = number,
            CompanyId = partner.CompanyId,
            BranchId = partner.BranchId,
            PartnerId = partner.Id,
            PartnerName = partner.Name,
            PartnerKind = partner.Kind,
            TerritoryId = partner.TerritoryId,
            Name = name.Trim(),
            StartDate = start,
            EndDate = end,
            Cost = Money.Round(cost, 0),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            RecordedByName = by.Name,
        };
        campaign.Raise(campaign.RecordedFact());
        return campaign;
    }

    public PromotionRecordedEvent RecordedFact() => new(
        Id, Number, Name, CompanyId, BranchId, new PartnerFact(PartnerId, PartnerName, PartnerKind, TerritoryId), StartDate, EndDate, Cost);
}
