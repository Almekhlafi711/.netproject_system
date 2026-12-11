using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Documents;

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
