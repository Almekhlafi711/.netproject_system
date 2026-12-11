using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Documents;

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
