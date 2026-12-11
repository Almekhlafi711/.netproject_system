using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Documents;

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

// طلب المخزون: المندوب يطلب ← أمين المستودع يحمّل (ينشئ تحويل تحميل) أو يرفض بسبب.
