using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Documents;

/// <summary>المستخدم كما يُثبَّت على المستند.</summary>
public sealed record Actor(Guid Id, string Name);

/// <summary>سطر كمية مدخل (صنف + كمية).</summary>
public sealed record QtyLine(Guid ProductId, decimal Quantity);

// ============================================================================
// التحويل: خروج من المصدر ← «في الطريق» (مسؤولية) ← استلام في الوجهة، مطابق أو بفروق تحتاج اعتماداً.
// ============================================================================

public enum TransferKind
{
    /// <summary>تحميل سيارة مندوب من المستودع (ناتج عن طلب مخزون).</summary>
    Loading = 0,

    /// <summary>تحويل بين موقعين.</summary>
    Transfer = 1,

    /// <summary>إرجاع بضاعة من السيارة للمستودع.</summary>
    Return = 2,
}

public enum TransferStatus
{
    InTransit = 0,
    Received = 1,
    PendingVariance = 2,
    Settled = 3,
}

/// <summary>تحويل مخزون بين موقعين (مستودع ← سيارة أو العكس) بمرحلتي صرف واستلام.</summary>
public sealed class StockTransfer : AuditableAggregateRoot
{
    private readonly List<TransferLine> _lines = [];

    private StockTransfer(Guid id)
        : base(id)
    {
    }

    private StockTransfer()
    {
    }

    public string Number { get; private set; } = null!;

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public TransferKind Kind { get; private set; }

    /// <summary>موقع المصدر.</summary>
    public Guid FromLocationId { get; private set; }

    /// <summary>اسم المصدر (نسخة للعرض).</summary>
    public string FromName { get; private set; } = null!;

    /// <summary>موقع الوجهة.</summary>
    public Guid ToLocationId { get; private set; }

    /// <summary>اسم الوجهة (نسخة للعرض).</summary>
    public string ToName { get; private set; } = null!;

    /// <summary>فريق السيارة الطرف في التحويل (لنطاق المشرف).</summary>
    public Guid? TeamId { get; private set; }

    /// <summary>مندوب السيارة الطرف في التحويل (لنطاق المندوب).</summary>
    public Guid? RepId { get; private set; }

    /// <summary>طلب التحميل الذي نشأ عنه التحويل.</summary>
    public Guid? RequestId { get; private set; }

    public TransferStatus Status { get; private set; }

    /// <summary>من صرف البضاعة.</summary>
    public Guid DispatchedById { get; private set; }

    /// <summary>اسم من صرف البضاعة.</summary>
    public string DispatchedByName { get; private set; } = null!;

    /// <summary>وقت الصرف (UTC).</summary>
    public DateTime DispatchedAtUtc { get; private set; }

    /// <summary>من استلم البضاعة.</summary>
    public Guid? ReceivedById { get; private set; }

    /// <summary>اسم المستلم.</summary>
    public string? ReceivedByName { get; private set; }

    /// <summary>وقت الاستلام (UTC).</summary>
    public DateTime? ReceivedAtUtc { get; private set; }

    /// <summary>ملاحظة الاستلام (سبب أي فرق).</summary>
    public string? ReceiveNote { get; private set; }

    /// <summary>من سوّى فرق الاستلام.</summary>
    public Guid? SettledById { get; private set; }

    /// <summary>اسم من سوّى الفرق.</summary>
    public string? SettledByName { get; private set; }

    /// <summary>وقت التسوية (UTC).</summary>
    public DateTime? SettledAtUtc { get; private set; }

    public string? Notes { get; private set; }

    public IReadOnlyCollection<TransferLine> Lines => _lines.AsReadOnly();

    public decimal VarianceQuantity => _lines.Sum(l => l.Dispatched - (l.Received ?? l.Dispatched));

    public static StockTransfer Dispatch(
        string number, TransferKind kind, StockLocation from, StockLocation to, IReadOnlyCollection<(ProductRef Product, decimal Quantity)> lines,
        Actor by, DateTime nowUtc, string? notes, Guid? requestId)
    {
        var van = to.Kind == LocationKind.Van ? to : from.Kind == LocationKind.Van ? from : null;
        var transfer = new StockTransfer(SequentialGuid.New())
        {
            Number = number,
            CompanyId = from.CompanyId,
            BranchId = from.BranchId,
            Kind = kind,
            FromLocationId = from.Id,
            FromName = from.Name,
            ToLocationId = to.Id,
            ToName = to.Name,
            TeamId = van?.TeamId,
            RepId = van?.RepId,
            RequestId = requestId,
            Status = TransferStatus.InTransit,
            DispatchedById = by.Id,
            DispatchedByName = by.Name,
            DispatchedAtUtc = nowUtc,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
        };
        transfer._lines.AddRange(lines.Select(l => new TransferLine(SequentialGuid.New(), transfer.Id, l.Product, l.Quantity)));
        return transfer;
    }

    /// <summary>
    /// الاستلام: الكمية المستلمة لكل صنف (لا تتجاوز المرسلة). المطابق يُغلق فوراً،
    /// والنقص يبقى «بانتظار اعتماد الفروق» مسؤوليةً حتى يعتمده شخص آخر.
    /// </summary>
    public Result Receive(IReadOnlyDictionary<Guid, decimal> received, Actor by, DateTime nowUtc, string? note)
    {
        if (Status != TransferStatus.InTransit)
        {
            return Result.Failure(InventoryErrors.InvalidStatus);
        }

        foreach (var line in _lines)
        {
            var qty = received.TryGetValue(line.ProductId, out var q) ? q : line.Dispatched;
            if (qty < 0 || qty > line.Dispatched)
            {
                return Result.Failure(InventoryErrors.ReceiveExceedsDispatched);
            }

            line.SetReceived(qty);
        }

        ReceivedById = by.Id;
        ReceivedByName = by.Name;
        ReceivedAtUtc = nowUtc;
        ReceiveNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        Status = VarianceQuantity == 0 ? TransferStatus.Received : TransferStatus.PendingVariance;
        return Result.Success();
    }

    /// <summary>اعتماد فروق الاستلام (BR-02: ليس المستلم ولا المرسل).</summary>
    public Result SettleVariance(Actor by, DateTime nowUtc)
    {
        if (Status != TransferStatus.PendingVariance)
        {
            return Result.Failure(InventoryErrors.InvalidStatus);
        }

        if (by.Id == ReceivedById || by.Id == DispatchedById)
        {
            return Result.Failure(InventoryErrors.SelfApproval);
        }

        Status = TransferStatus.Settled;
        SettledById = by.Id;
        SettledByName = by.Name;
        SettledAtUtc = nowUtc;
        return Result.Success();
    }
}

/// <summary>سطر صنف في تحويل مخزون: المصروف من المصدر والمستلم في الوجهة.</summary>
public sealed class TransferLine : Entity
{
    internal TransferLine(Guid id, Guid transferId, ProductRef product, decimal dispatched)
        : base(id)
    {
        StockTransferId = transferId;
        ProductId = product.Id;
        ProductCode = product.Code;
        ProductName = product.Name;
        UnitCost = product.UnitCost;
        Dispatched = dispatched;
    }

    private TransferLine()
    {
    }

    public Guid StockTransferId { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductCode { get; private set; } = null!;

    public string ProductName { get; private set; } = null!;

    public decimal UnitCost { get; private set; }

    /// <summary>الكمية المصروفة من موقع المصدر.</summary>
    public decimal Dispatched { get; private set; }

    /// <summary>الكمية المستلمة في الوجهة؛ الفرق عن المصروف عجز يُسوّى.</summary>
    public decimal? Received { get; private set; }

    public ProductRef Product => new(ProductId, ProductCode, ProductName, UnitCost);

    internal void SetReceived(decimal qty) => Received = qty;
}

// ============================================================================
// طلب المخزون: المندوب يطلب ← أمين المستودع يحمّل (ينشئ تحويل تحميل) أو يرفض بسبب.
// ============================================================================

public enum RequestStatus
{
    Submitted = 0,
    Loaded = 1,
    Rejected = 2,
    Cancelled = 3,
}

/// <summary>طلب تحميل بضاعة من المندوب لسيارته، يُعالجه أمين المستودع بتحويل.</summary>
public sealed class StockRequest : AuditableAggregateRoot
{
    private readonly List<RequestLine> _lines = [];

    private StockRequest(Guid id)
        : base(id)
    {
    }

    private StockRequest()
    {
    }

    public string Number { get; private set; } = null!;

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid RepId { get; private set; }

    public string RepName { get; private set; } = null!;

    public Guid? TeamId { get; private set; }

    /// <summary>سيارة المندوب (موقع المخزون) التي سيُحمَّل إليها.</summary>
    public Guid VanId { get; private set; }

    /// <summary>اسم السيارة (نسخة للعرض).</summary>
    public string VanName { get; private set; } = null!;

    public Guid WarehouseId { get; private set; }

    /// <summary>اسم المستودع المطلوب منه (نسخة للعرض).</summary>
    public string WarehouseName { get; private set; } = null!;

    /// <summary>اليوم الذي يحتاج فيه المندوب البضاعة.</summary>
    public DateOnly NeededFor { get; private set; }

    public RequestStatus Status { get; private set; }

    public string? Notes { get; private set; }

    /// <summary>سبب الرفض.</summary>
    public string? RejectReason { get; private set; }

    /// <summary>التحويل الذي نُفّذ به الطلب.</summary>
    public Guid? TransferId { get; private set; }

    /// <summary>أمين المستودع الذي عالج الطلب.</summary>
    public Guid? HandledById { get; private set; }

    /// <summary>اسم من عالج الطلب.</summary>
    public string? HandledByName { get; private set; }

    /// <summary>وقت المعالجة (UTC).</summary>
    public DateTime? HandledAtUtc { get; private set; }

    public IReadOnlyCollection<RequestLine> Lines => _lines.AsReadOnly();

    public static StockRequest Submit(string number, StockLocation van, StockLocation warehouse, IReadOnlyCollection<(ProductRef Product, decimal Quantity)> lines, DateOnly neededFor, string? notes)
    {
        var request = new StockRequest(SequentialGuid.New())
        {
            Number = number,
            CompanyId = van.CompanyId,
            BranchId = van.BranchId,
            RepId = van.RepId!.Value,
            RepName = van.RepName!,
            TeamId = van.TeamId,
            VanId = van.Id,
            VanName = van.Name,
            WarehouseId = warehouse.Id,
            WarehouseName = warehouse.Name,
            NeededFor = neededFor,
            Status = RequestStatus.Submitted,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
        };
        request._lines.AddRange(lines.Select(l => new RequestLine(SequentialGuid.New(), request.Id, l.Product, l.Quantity)));
        return request;
    }

    public Result MarkLoaded(Guid transferId, Actor by, DateTime nowUtc)
    {
        if (Status != RequestStatus.Submitted)
        {
            return Result.Failure(InventoryErrors.InvalidStatus);
        }

        Status = RequestStatus.Loaded;
        TransferId = transferId;
        Stamp(by, nowUtc);
        return Result.Success();
    }

    public Result Reject(string reason, Actor by, DateTime nowUtc)
    {
        if (Status != RequestStatus.Submitted)
        {
            return Result.Failure(InventoryErrors.InvalidStatus);
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(InventoryErrors.ReasonRequired);
        }

        Status = RequestStatus.Rejected;
        RejectReason = reason.Trim();
        Stamp(by, nowUtc);
        return Result.Success();
    }

    public Result Cancel(Guid byRepId)
    {
        if (Status != RequestStatus.Submitted)
        {
            return Result.Failure(InventoryErrors.InvalidStatus);
        }

        if (byRepId != RepId)
        {
            return Result.Failure(InventoryErrors.NotYourVan);
        }

        Status = RequestStatus.Cancelled;
        return Result.Success();
    }

    private void Stamp(Actor by, DateTime nowUtc)
    {
        HandledById = by.Id;
        HandledByName = by.Name;
        HandledAtUtc = nowUtc;
    }
}

/// <summary>سطر صنف في طلب التحميل بالكمية المطلوبة.</summary>
public sealed class RequestLine : Entity
{
    internal RequestLine(Guid id, Guid requestId, ProductRef product, decimal quantity)
        : base(id)
    {
        StockRequestId = requestId;
        ProductId = product.Id;
        ProductCode = product.Code;
        ProductName = product.Name;
        UnitCost = product.UnitCost;
        Quantity = quantity;
    }

    private RequestLine()
    {
    }

    public Guid StockRequestId { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductCode { get; private set; } = null!;

    public string ProductName { get; private set; } = null!;

    public decimal UnitCost { get; private set; }

    public decimal Quantity { get; private set; }
}

// ============================================================================
// الجرد: عدّ أعمى (لا يرى العادّ رصيد النظام) ← اعتماد من شخص آخر ← حركة تسوية مستقلة لكل فرق (BR-09).
// ============================================================================

public enum CountStatus
{
    Submitted = 0,
    Approved = 1,
    Rejected = 2,
}

/// <summary>جرد موقع مخزون (مستودع أو سيارة) بأسطره، يُعتمد ثم تُرحَّل فروقه حركات تسوية.</summary>
public sealed class StockCount : AuditableAggregateRoot
{
    private readonly List<CountLine> _lines = [];

    private StockCount(Guid id)
        : base(id)
    {
    }

    private StockCount()
    {
    }

    public string Number { get; private set; } = null!;

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid LocationId { get; private set; }

    /// <summary>اسم الموقع المجرود (نسخة للعرض).</summary>
    public string LocationName { get; private set; } = null!;

    public Guid? TeamId { get; private set; }

    public Guid? RepId { get; private set; }

    /// <summary>المستخدم الذي نفّذ الجرد.</summary>
    public Guid CountedById { get; private set; }

    /// <summary>اسم منفّذ الجرد.</summary>
    public string CountedByName { get; private set; } = null!;

    /// <summary>وقت الجرد (UTC).</summary>
    public DateTime CountedAtUtc { get; private set; }

    public CountStatus Status { get; private set; }

    public string? Notes { get; private set; }

    public Guid? ReviewedById { get; private set; }

    public string? ReviewedByName { get; private set; }

    public DateTime? ReviewedAtUtc { get; private set; }

    public string? ReviewNote { get; private set; }

    public IReadOnlyCollection<CountLine> Lines => _lines.AsReadOnly();

    /// <summary>
    /// تسجيل الجرد: رصيد النظام يُلتقط هنا في الخادم لحظة التسليم، لا يُرسل من الواجهة،
    /// فلا يستطيع العادّ «مطابقة» عدّه مع النظام بدل العدّ الفعلي.
    /// </summary>
    public static StockCount Submit(string number, StockLocation location, IReadOnlyCollection<(ProductRef Product, decimal System, decimal Counted)> lines, Actor by, DateTime nowUtc, string? notes)
    {
        var count = new StockCount(SequentialGuid.New())
        {
            Number = number,
            CompanyId = location.CompanyId,
            BranchId = location.BranchId,
            LocationId = location.Id,
            LocationName = location.Name,
            TeamId = location.TeamId,
            RepId = location.RepId,
            CountedById = by.Id,
            CountedByName = by.Name,
            CountedAtUtc = nowUtc,
            Status = CountStatus.Submitted,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
        };
        count._lines.AddRange(lines.Select(l => new CountLine(SequentialGuid.New(), count.Id, l.Product, l.System, l.Counted)));
        return count;
    }

    /// <summary>BR-02: المندوب لا يعتمد تسوية فروق عهدته، ولا يعتمد المستخدم ما سجّله.</summary>
    public Result Review(bool approve, Actor by, string? note, DateTime nowUtc)
    {
        if (Status != CountStatus.Submitted)
        {
            return Result.Failure(InventoryErrors.InvalidStatus);
        }

        if (by.Id == CountedById || by.Id == RepId)
        {
            return Result.Failure(InventoryErrors.SelfApproval);
        }

        if (!approve && string.IsNullOrWhiteSpace(note))
        {
            return Result.Failure(InventoryErrors.ReasonRequired);
        }

        Status = approve ? CountStatus.Approved : CountStatus.Rejected;
        ReviewedById = by.Id;
        ReviewedByName = by.Name;
        ReviewedAtUtc = nowUtc;
        ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        return Result.Success();
    }
}

/// <summary>سطر جرد: الكمية في النظام مقابل المعدود فعلاً لصنف واحد.</summary>
public sealed class CountLine : Entity
{
    internal CountLine(Guid id, Guid countId, ProductRef product, decimal system, decimal counted)
        : base(id)
    {
        StockCountId = countId;
        ProductId = product.Id;
        ProductCode = product.Code;
        ProductName = product.Name;
        UnitCost = product.UnitCost;
        SystemQuantity = system;
        CountedQuantity = counted;
    }

    private CountLine()
    {
    }

    public Guid StockCountId { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductCode { get; private set; } = null!;

    public string ProductName { get; private set; } = null!;

    public decimal UnitCost { get; private set; }

    /// <summary>الكمية في النظام لحظة الجرد.</summary>
    public decimal SystemQuantity { get; private set; }

    /// <summary>الكمية المعدودة فعلاً؛ الفرق عن النظام تسوية تحتاج اعتماداً.</summary>
    public decimal CountedQuantity { get; private set; }

    public decimal Difference => CountedQuantity - SystemQuantity;

    public ProductRef Product => new(ProductId, ProductCode, ProductName, UnitCost);
}
