using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Stock;

/// <summary>
/// رصيد صنف في موقع: إسقاط (Projection) يُحدَّث في معاملة الحركة نفسها، ويشير لآخر حركة أثرت فيه.
/// لا يُعدَّل مباشرة أبداً، بل عبر <see cref="StockLedger"/> فقط.
/// </summary>
[NotAudited("رصيد مشتق من دفتر الحركات يتغير مع كل حركة")]
public sealed class StockBalance : AggregateRoot
{
    private StockBalance(Guid id)
        : base(id)
    {
    }

    private StockBalance()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid LocationId { get; private set; }

    public Guid? RepId { get; private set; }

    public Guid? TeamId { get; private set; }

    public Guid ProductId { get; private set; }

    public decimal Quantity { get; private set; }

    /// <summary>آخر حركة غيّرت الرصيد.</summary>
    public Guid? LastMovementId { get; private set; }

    /// <summary>وقت آخر تحديث للرصيد (UTC).</summary>
    public DateTime UpdatedAtUtc { get; private set; }

    public static StockBalance Empty(StockLocation location, Guid productId) => new(SequentialGuid.New())
    {
        CompanyId = location.CompanyId, BranchId = location.BranchId, LocationId = location.Id, RepId = location.RepId, TeamId = location.TeamId, ProductId = productId,
    };

    internal void Apply(StockMovement movement)
    {
        Quantity += movement.Quantity;
        LastMovementId = movement.Id;
        UpdatedAtUtc = movement.OccurredAtUtc;
    }
}
