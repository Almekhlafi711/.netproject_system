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

    /// <summary>ملاحظة الاستلام.</summary>
    public string? ReceiveNote { get; private set; }

    /// <summary>من سوّى فرق الاستلام (معتمد، أو system:auto-tolerance).</summary>
    public string? SettledByName { get; private set; }

    /// <summary>وقت التسوية (UTC).</summary>
    public DateTime? SettledAtUtc { get; private set; }

    public string? Notes { get; private set; }

    public IReadOnlyCollection<TransferLine> Lines => _lines.AsReadOnly();

    /// <summary>جولات العدّ: 1 بعد الاستلام الأول، وتزيد بكل إعادة عدّ.</summary>
    public int Round { get; private set; }

    /// <summary>النقص الصافي لا يُستعمل حساباً (لا مقاصة)؛ للعرض: مجموع النقص والزيادة.</summary>
    public decimal VarianceQuantity => _lines.Sum(l => Math.Abs((l.Received ?? l.Dispatched) - l.Dispatched));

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
    /// الاستلام (F5.5): العدد المبلَّغ لكل صنف من بضاعة هذا التحويل وحده، يُحفظ كاملاً وإن زاد على المصروف (D5.9). يعيد ما
    /// يُدخل الوجهة الآن لكل صنف، مرة واحدة: الأقل من المبلَّغ والمصروف، ناقصاً ما دخل من هذا التحويل في جولة سابقة. رصيد
    /// الوجهة السابق لا يدخل المقارنة. وفي إعادة العدّ لا ينزل العدد عما دخل. المطابق يُغلق، والفرق ينتظر حالته.
    /// </summary>
    public Result<IReadOnlyDictionary<Guid, decimal>> Receive(IReadOnlyDictionary<Guid, decimal> reported, Actor by, DateTime nowUtc, string? note)
    {
        if (Status is not (TransferStatus.InTransit or TransferStatus.Recount))
        {
            return InventoryErrors.InvalidStatus;
        }

        var counts = _lines.ToDictionary(l => l.Id, l => reported.TryGetValue(l.ProductId, out var q) ? q : l.Dispatched);
        if (counts.Values.Any(q => q < 0))
        {
            return InventoryErrors.NegativeReceipt;
        }

        if (_lines.Any(l => counts[l.Id] < l.Entered))
        {
            return InventoryErrors.RecountBelowEntered;
        }

        var toEnter = new Dictionary<Guid, decimal>();
        foreach (var line in _lines)
        {
            var entering = line.SetReceived(counts[line.Id]);
            if (entering > 0)
            {
                toEnter[line.ProductId] = entering;
            }
        }

        Round++;
        ReceivedById = by.Id;
        ReceivedByName = by.Name;
        ReceivedAtUtc = nowUtc;
        ReceiveNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        Status = _lines.All(l => l.Received == l.Dispatched) ? TransferStatus.Received : TransferStatus.PendingVariance;
        return toEnter;
    }

    /// <summary>نُفّذت تسوية الفرق (آلياً أو باعتماد مستقل): يُغلق التحويل.</summary>
    public Result Settle(string byName, DateTime nowUtc)
    {
        if (Status != TransferStatus.PendingVariance)
        {
            return Result.Failure(InventoryErrors.InvalidStatus);
        }

        Status = TransferStatus.Settled;
        SettledByName = byName;
        SettledAtUtc = nowUtc;
        return Result.Success();
    }

    /// <summary>رُفض الفرق أو أُعيد: ينتظر التحويل عدّاً جديداً من المستلم.</summary>
    public Result SendBackForRecount()
    {
        if (Status != TransferStatus.PendingVariance)
        {
            return Result.Failure(InventoryErrors.InvalidStatus);
        }

        Status = TransferStatus.Recount;
        return Result.Success();
    }
}
