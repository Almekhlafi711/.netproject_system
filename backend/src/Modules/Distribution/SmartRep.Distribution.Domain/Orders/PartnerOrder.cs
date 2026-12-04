using System.Globalization;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Domain.Orders;

public sealed record Actor(Guid Id, string Name);

/// <summary>شروط الشريك كما تُثبَّت على الطلبية لحظة تسجيلها (تعديل الشروط لاحقاً لا يغيّر طلبيات سابقة).</summary>
public sealed record PartnerSnapshot(
    Guid Id, string Code, string Name, string Kind, Guid CompanyId, Guid BranchId, Guid? TerritoryId,
    decimal TradeDiscountPercent, int PaymentTermDays, decimal CreditLimit, IReadOnlyList<IncentiveTierFact> Tiers, bool CreditHold = false)
{
    public PartnerFact Fact => new(Id, Name, Kind, TerritoryId);

    /// <summary>الشرائح نصاً مضغوطاً للحفظ (كمية:نسبة;...)، ليُعاد بناء الحدث للطلبيات السابقة.</summary>
    public string TiersText => string.Join(';', Tiers.Select(t => string.Create(CultureInfo.InvariantCulture, $"{t.MinQuantity}:{t.BonusPercent}")));

    public static IReadOnlyList<IncentiveTierFact> ParseTiers(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? []
            : text.Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Split(':'))
                .Select(p => new IncentiveTierFact(decimal.Parse(p[0], CultureInfo.InvariantCulture), decimal.Parse(p[1], CultureInfo.InvariantCulture)))
                .ToList();
}

/// <summary>سطر مسعَّر بقائمة الأسعار السارية وتكلفة الصنف الحالية.</summary>
public sealed record PricedOrderLine(Guid ProductId, string Code, string Name, string Category, string Unit, decimal Quantity, decimal ListPrice, decimal TaxRate, decimal UnitCost);

public enum PartnerOrderStatus
{
    /// <summary>تتجاوز الحد الائتماني للشريك: بلا رقم ولا صرف حتى يُعتمد (BR-06).</summary>
    PendingApproval = 0,

    /// <summary>مرحّلة برقم رسمي وصُرفت من المستودع: لا تُعدَّل ولا تُحذف (BR-07).</summary>
    Posted = 1,

    Rejected = 2,

    Cancelled = 3,
}

/// <summary>
/// طلبية موزع أو وكيل (FR-15): تُسعَّر بقائمة الأسعار، ويُخصم منها الخصم التجاري المتفق عليه، وتُصرف من مستودع الفرع.
/// الآجل بأجل الشريك، وتجاوز حده الائتماني يوقفها حتى الاعتماد. ترحيلها يرفع حدثاً يحمّلها محرك الربحية بتكاليفها.
/// </summary>
public sealed class PartnerOrder : AuditableAggregateRoot
{
    private readonly List<PartnerOrderLine> _lines = [];

    private PartnerOrder(Guid id)
        : base(id)
    {
    }

    private PartnerOrder()
    {
    }

    public string? Number { get; private set; }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid PartnerId { get; private set; }

    /// <summary>رمز الشريك وقت الطلبية (نسخة للعرض).</summary>
    public string PartnerCode { get; private set; } = null!;

    public string PartnerName { get; private set; } = null!;

    /// <summary>Distributor أو Agent.</summary>
    public string PartnerKind { get; private set; } = null!;

    public Guid? TerritoryId { get; private set; }

    /// <summary>شرائح الحافز السارية وقت الطلبية بصيغة «الحد:النسبة» مفصولة بفواصل منقوطة، تُحفظ لتبقى الربحية التاريخية ثابتة إن تغيّر العقد.</summary>
    public string IncentiveTiers { get; private set; } = string.Empty;

    public Guid WarehouseId { get; private set; }

    /// <summary>تاريخ الطلبية.</summary>
    public DateOnly OrderDate { get; private set; }

    public DateOnly DueDate { get; private set; }

    /// <summary>أجل السداد بالأيام كما كان في العقد وقت الطلبية.</summary>
    public int TermDays { get; private set; }

    /// <summary>نسبة الخصم التجاري المطبّقة وقت الطلبية.</summary>
    public decimal TradeDiscountPercent { get; private set; }

    /// <summary>إجمالي الطلبية قبل الخصم.</summary>
    public decimal Gross { get; private set; }

    /// <summary>إجمالي الخصم التجاري.</summary>
    public decimal TradeDiscount { get; private set; }

    public decimal Net { get; private set; }

    /// <summary>إجمالي الضريبة.</summary>
    public decimal Tax { get; private set; }

    public decimal Total { get; private set; }

    public decimal Cost { get; private set; }

    /// <summary>ما سُدّد من الطلبية بسندات القبض.</summary>
    public decimal Paid { get; private set; }

    /// <summary>قيمة ما أُرجع من الطلبية.</summary>
    public decimal Returned { get; private set; }

    /// <summary>المستحق على الشريك من الطلبية (قد يكون سالباً = رصيد دائن له بعد مرتجع لطلبية مسددة).</summary>
    public decimal Balance { get; private set; }

    public PartnerOrderStatus Status { get; private set; }

    /// <summary>الانكشاف الائتماني عند الإنشاء: رصيد الشريك المفتوح + إجمالي هذه الطلبية، يُقارن بالحد الائتماني.</summary>
    public decimal ExposureAtCreation { get; private set; }

    /// <summary>صافي الربح المتوقع لحظة الإدخال (بالمحرك نفسه قبل التوريد). سالب = طلبية خاسرة أُوقفت لقرار الإدارة.</summary>
    public decimal? ExpectedNetProfit { get; private set; }

    public bool HeldForLoss => ExpectedNetProfit < 0;

    /// <summary>المستخدم الذي سجّل الطلبية.</summary>
    public Guid RecordedById { get; private set; }

    public string RecordedByName { get; private set; } = null!;

    public DateTime? PostedAtUtc { get; private set; }

    public string? DecidedByName { get; private set; }

    public string? DecisionNote { get; private set; }

    public string? Notes { get; private set; }

    public IReadOnlyCollection<PartnerOrderLine> Lines => _lines.AsReadOnly();

    /// <summary>
    /// ينشئ الطلبية. إن تجاوز الرصيد المفتوح للشريك مع قيمتها حده الائتماني تبقى بانتظار الاعتماد (BR-06)،
    /// وإلا فهي جاهزة للترحيل (الرقم والصرف في معاملة المستدعي).
    /// </summary>
    public static Result<PartnerOrder> Create(
        PartnerSnapshot partner, Guid warehouseId, IReadOnlyList<PricedOrderLine> lines, decimal openBalance, DateOnly date, Actor by, string? notes,
        bool migrated = false, decimal? expectedNetProfit = null)
    {
        if (lines.Count == 0 || lines.Any(l => l.Quantity <= 0))
        {
            return DistributionErrors.EmptyLines;
        }

        if (lines.Select(l => l.ProductId).Distinct().Count() != lines.Count)
        {
            return DistributionErrors.DuplicateLines;
        }

        var order = new PartnerOrder(SequentialGuid.New())
        {
            CompanyId = partner.CompanyId,
            BranchId = partner.BranchId,
            PartnerId = partner.Id,
            PartnerCode = partner.Code,
            PartnerName = partner.Name,
            PartnerKind = partner.Kind,
            TerritoryId = partner.TerritoryId,
            IncentiveTiers = partner.TiersText,
            WarehouseId = warehouseId,
            OrderDate = date,
            TermDays = partner.PaymentTermDays,
            DueDate = date.AddDays(partner.PaymentTermDays),
            TradeDiscountPercent = partner.TradeDiscountPercent,
            RecordedById = by.Id,
            RecordedByName = by.Name,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
        };

        foreach (var l in lines)
        {
            order._lines.Add(PartnerOrderLine.Create(order.Id, l, partner.TradeDiscountPercent));
        }

        order.Gross = order._lines.Sum(l => l.Gross);
        order.TradeDiscount = order._lines.Sum(l => l.TradeDiscount);
        order.Net = order._lines.Sum(l => l.Net);
        order.Tax = order._lines.Sum(l => l.Tax);
        order.Total = order._lines.Sum(l => l.LineTotal);
        order.Cost = order._lines.Sum(l => l.CostAmount);
        order.Balance = order.Total;
        order.ExposureAtCreation = openBalance + order.Total;
        order.ExpectedNetProfit = expectedNetProfit;

        // BR-06: الأجل يُمنح ضمن الحد الائتماني؛ ما يتجاوزه يحتاج قراراً موثقاً
        // (المستندات المنقولة من النظام السابق رُحّلت هناك، فتُنقل مرحّلة كما هي)
        // FR-31: الشريك المجمَّد ائتمانه بتوصية معتمدة تمر كل طلبياته بالاعتماد مهما كان رصيده
        // FR-30: الطلبية التي ستُرحَّل خاسرة (صافي ربحها المتوقع سالب) لا تُوزَّع قبل قرار موثق بأرقامها
        order.Status = !migrated && (partner.CreditHold || (partner.CreditLimit > 0 && order.ExposureAtCreation > partner.CreditLimit) || expectedNetProfit < 0)
            ? PartnerOrderStatus.PendingApproval
            : PartnerOrderStatus.Posted;
        return order;
    }

    /// <summary>ترحيل برقم رسمي بعد صرف المخزون في المعاملة نفسها (مباشرة أو بعد الاعتماد).</summary>
    public void Post(string number, DateTime nowUtc, string? decidedBy = null, string? note = null)
    {
        Number = number;
        Status = PartnerOrderStatus.Posted;
        PostedAtUtc = nowUtc;
        DecidedByName = decidedBy;
        DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        Raise(PostedFact());
    }

    public Result Reject(string by, string? note)
    {
        if (Status != PartnerOrderStatus.PendingApproval)
        {
            return Result.Failure(DistributionErrors.OrderNotPending);
        }

        Status = PartnerOrderStatus.Rejected;
        DecidedByName = by;
        DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        return Result.Success();
    }

    /// <summary>
    /// تطلب الطلبية الموقوفة اعتمادها (FR-30، BR-06): الطلب يُحفظ معها في معاملتها، ويفتحه المحرك بعد الحفظ (F2.2b).
    /// </summary>
    public void RequestApproval(ApprovalRequestedEvent request)
    {
        if (Status != PartnerOrderStatus.PendingApproval || !request.IsFor(ApprovalTypes.PartnerOrder, Id))
        {
            throw new InvalidOperationException("لا تطلب الاعتماد إلا طلبية موقوفة، بطلب لها.");
        }

        Raise(request);
    }

    /// <summary>إلغاء الطلبية الموقوفة قبل القرار، ومعه يُسحب طلب اعتمادها في المعاملة نفسها (F2.2b).</summary>
    public Result Cancel(Actor by)
    {
        if (Status != PartnerOrderStatus.PendingApproval)
        {
            return Result.Failure(DistributionErrors.OrderNotPending);
        }

        Status = PartnerOrderStatus.Cancelled;
        Raise(new ApprovalWithdrawnEvent(ApprovalTypes.PartnerOrder, Id, by.Id, by.Name));
        return Result.Success();
    }

    public Result ApplyPayment(decimal amount)
    {
        if (Status != PartnerOrderStatus.Posted)
        {
            return Result.Failure(DistributionErrors.OrderNotPosted);
        }

        if (amount > Balance)
        {
            return Result.Failure(DistributionErrors.AllocationExceedsOrder);
        }

        Paid += amount;
        Balance = Total - Paid - Returned;
        return Result.Success();
    }

    /// <summary>مرتجع: يُخفَّض المستحق بقيمته، ويُسجَّل المرتجع على السطور (لا يُرتجع أكثر مما صُرف).</summary>
    public Result ApplyReturn(IEnumerable<(Guid ProductId, decimal Quantity)> lines, decimal value)
    {
        if (Status != PartnerOrderStatus.Posted)
        {
            return Result.Failure(DistributionErrors.OrderNotPosted);
        }

        foreach (var (productId, quantity) in lines)
        {
            var line = _lines.FirstOrDefault(l => l.ProductId == productId);
            if (line is null || line.Quantity - line.ReturnedQuantity < quantity)
            {
                return Result.Failure(DistributionErrors.ReturnExceedsShipped);
            }

            line.Return(quantity);
        }

        Returned += value;
        Balance = Total - Paid - Returned;
        return Result.Success();
    }

    public PartnerOrderPostedEvent PostedFact() => new(
        Id, Number ?? string.Empty, CompanyId, BranchId, new PartnerFact(PartnerId, PartnerName, PartnerKind, TerritoryId), OrderDate, TermDays, Total,
        _lines.Select(l => new ChannelLineFact(l.ProductId, l.ProductName, l.Category, l.Quantity, l.Gross, l.TradeDiscount, l.Net, l.CostAmount)).ToList(),
        PartnerSnapshot.ParseTiers(IncentiveTiers));
}

/// <summary>سطر صنف في طلبية شريك بسعره وخصمه التجاري وضريبته.</summary>
public sealed class PartnerOrderLine : Entity
{
    private PartnerOrderLine(Guid id)
        : base(id)
    {
    }

    private PartnerOrderLine()
    {
    }

    public Guid OrderId { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductCode { get; private set; } = null!;

    public string ProductName { get; private set; } = null!;

    public string Category { get; private set; } = null!;

    public string Unit { get; private set; } = null!;

    public decimal Quantity { get; private set; }

    /// <summary>سعر الوحدة من قائمة الأسعار الافتراضية قبل الخصم التجاري.</summary>
    public decimal ListPrice { get; private set; }

    /// <summary>إجمالي السطر قبل الخصم (الكمية × سعر القائمة).</summary>
    public decimal Gross { get; private set; }

    /// <summary>قيمة الخصم التجاري على السطر بنسبة عقد الشريك.</summary>
    public decimal TradeDiscount { get; private set; }

    public decimal Net { get; private set; }

    public decimal TaxRate { get; private set; }

    /// <summary>قيمة الضريبة على صافي السطر.</summary>
    public decimal Tax { get; private set; }

    /// <summary>إجمالي السطر شاملاً الضريبة.</summary>
    public decimal LineTotal { get; private set; }

    /// <summary>تكلفة الوحدة المثبّتة لحظة الطلبية (BR-15).</summary>
    public decimal UnitCost { get; private set; }

    public decimal CostAmount { get; private set; }

    /// <summary>ما أُرجع من كمية السطر حتى الآن؛ لا يتجاوز الكمية المسحوبة.</summary>
    public decimal ReturnedQuantity { get; private set; }

    internal static PartnerOrderLine Create(Guid orderId, PricedOrderLine l, decimal tradeDiscountPercent)
    {
        // المبالغ لأقرب ريال كما في الفواتير (الوحدة الأصغر المتداولة)، والتكلفة بخانتين
        var gross = Money.Round(l.Quantity * l.ListPrice, 0);
        var discount = Money.Round(gross * tradeDiscountPercent / 100, 0);
        var net = gross - discount;
        var tax = Money.Round(net * l.TaxRate / 100, 0);
        return new PartnerOrderLine(SequentialGuid.New())
        {
            OrderId = orderId,
            ProductId = l.ProductId,
            ProductCode = l.Code,
            ProductName = l.Name,
            Category = l.Category,
            Unit = l.Unit,
            Quantity = l.Quantity,
            ListPrice = l.ListPrice,
            Gross = gross,
            TradeDiscount = discount,
            Net = net,
            TaxRate = l.TaxRate,
            Tax = tax,
            LineTotal = net + tax,
            UnitCost = l.UnitCost,
            CostAmount = Money.Round(l.Quantity * l.UnitCost, Money.DisplayScale),
        };
    }

    /// <summary>صافي الوحدة بلا ضريبة (بعد الخصم التجاري) لاحتساب المرتجع بالقيمة الأصلية.</summary>
    public decimal UnitNet => Quantity == 0 ? 0 : Net / Quantity;

    public decimal UnitTotal => Quantity == 0 ? 0 : LineTotal / Quantity;

    internal void Return(decimal quantity) => ReturnedQuantity += quantity;
}
