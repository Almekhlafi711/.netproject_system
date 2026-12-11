using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Documents;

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
