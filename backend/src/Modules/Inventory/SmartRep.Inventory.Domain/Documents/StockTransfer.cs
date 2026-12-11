using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Contracts;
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

    /// <summary>سبب فرق الاستلام، وهو إلزامي متى وُجد فرق (F5.5).</summary>
    public VarianceReason? VarianceReason { get; private set; }

    /// <summary>المسؤول عن فرق الاستلام: من صرف لنقص الصرف، ومن استلم للتلف أو الفقد (D5.7).</summary>
    public Guid? ResponsibleId { get; private set; }

    /// <summary>اسم المسؤول عن فرق الاستلام.</summary>
    public string? ResponsibleName { get; private set; }

    /// <summary>ملاحظة من أعاد الفرق للعدّ (رفض الاعتماد أو إعادته).</summary>
    public string? RecountNote { get; private set; }

    /// <summary>وقت إعادة الفرق للعدّ (UTC).</summary>
    public DateTime? RecountAtUtc { get; private set; }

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

    /// <summary>الفرق لكل صنف: ما صُرف ولم يُستلم.</summary>
    public IReadOnlyList<(ProductRef Product, decimal Quantity)> VarianceLines =>
        _lines.Where(l => l.Received < l.Dispatched).Select(l => (l.Product, l.Dispatched - l.Received!.Value)).ToList();

    /// <summary>
    /// الاستلام أو إعادة العدّ (F5.5): الكمية المستلمة لكل صنف لا تتجاوز المرسلة، ولا تقل في إعادة العدّ عما دخل الوجهة من قبل
    /// (ما دخل لا يخرج إلا بحركة). أي فرق يلزمه سبب يحدد المسؤول عنه؛ ما كان ضمن حد التسامح يُسوّى آلياً، وما تجاوزه ينتظر
    /// الاعتماد. يعيد ما يدخل الوجهة الآن من كل صنف.
    /// </summary>
    public Result<IReadOnlyList<(ProductRef Product, decimal Quantity)>> Receive(
        IReadOnlyDictionary<Guid, decimal> received, Actor by, DateTime nowUtc, VarianceReason? reason, string? note, decimal tolerancePercent)
    {
        if (Status is not (TransferStatus.InTransit or TransferStatus.Recount))
        {
            return InventoryErrors.InvalidStatus;
        }

        var counted = new List<(TransferLine Line, decimal Quantity)>(_lines.Count);
        foreach (var line in _lines)
        {
            var qty = received.TryGetValue(line.ProductId, out var q) ? q : line.Dispatched;
            if (qty < 0 || qty > line.Dispatched)
            {
                return InventoryErrors.ReceiveExceedsDispatched;
            }

            if (qty < (line.Received ?? 0))
            {
                return InventoryErrors.RecountBelowReceived;
            }

            counted.Add((line, qty));
        }

        var variance = counted.Sum(c => c.Line.Dispatched - c.Quantity);
        if (variance > 0 && reason is null)
        {
            return InventoryErrors.VarianceReasonRequired;
        }

        List<(ProductRef Product, decimal Quantity)> entered = counted
            .Select(c => (c.Line.Product, c.Quantity - (c.Line.Received ?? 0)))
            .Where(e => e.Item2 > 0)
            .ToList();
        foreach (var (line, qty) in counted)
        {
            line.SetReceived(qty);
        }

        ReceivedById = by.Id;
        ReceivedByName = by.Name;
        ReceivedAtUtc = nowUtc;
        ReceiveNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        (RecountNote, RecountAtUtc) = (null, null);
        if (variance == 0)
        {
            Status = TransferStatus.Received;
            (VarianceReason, ResponsibleId, ResponsibleName) = (null, null, null);
            return entered;
        }

        VarianceReason = reason;
        (ResponsibleId, ResponsibleName) = reason == Documents.VarianceReason.ShortDispatched ? (DispatchedById, DispatchedByName) : (by.Id, by.Name);
        var percent = variance / _lines.Sum(l => l.Dispatched) * 100;
        if (tolerancePercent > 0 && percent <= tolerancePercent)
        {
            Status = TransferStatus.Settled;
            SettledAtUtc = nowUtc;
        }
        else
        {
            Status = TransferStatus.PendingVariance;
        }

        return entered;
    }

    /// <summary>يطلب فرق الاستلام فوق حد التسامح اعتماده: الطلب يُحفظ معه في معاملته، ويفتحه المحرك بعد الحفظ (F2.2b).</summary>
    public void RequestApproval(ApprovalRequestedEvent request)
    {
        if (Status != TransferStatus.PendingVariance || !request.IsFor(ApprovalTypes.TransferVariance, Id))
        {
            throw new InvalidOperationException("لا يطلب الاعتماد إلا تحويل فرقه بانتظاره، بطلب له.");
        }

        Raise(request);
    }

    /// <summary>رُفض الفرق أو أُعيد: يعود المستلم للعدّ، ويسقط السبب والمسؤول حتى يحددهما العدّ الجديد (F5.5).</summary>
    public Result SendBackForRecount(Actor by, string? note, DateTime nowUtc)
    {
        if (Status != TransferStatus.PendingVariance)
        {
            return Result.Failure(InventoryErrors.InvalidStatus);
        }

        Status = TransferStatus.Recount;
        (VarianceReason, ResponsibleId, ResponsibleName) = (null, null, null);
        RecountNote = string.IsNullOrWhiteSpace(note) ? by.Name : $"{by.Name}: {note.Trim()}";
        RecountAtUtc = nowUtc;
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
