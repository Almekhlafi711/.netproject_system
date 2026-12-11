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

    /// <summary>آخر عدد مبلَّغ في الوجهة، كاملاً وإن زاد على المصروف (D5.9).</summary>
    public decimal? Received { get; private set; }

    /// <summary>ما دخل رصيد الوجهة من هذا السطر بالاستلام (لا يتجاوز المصروف)، فلا يُدخل مرتين في إعادة العدّ.</summary>
    public decimal Entered { get; private set; }

    public ProductRef Product => new(ProductId, ProductCode, ProductName, UnitCost);

    /// <summary>يسجل العدد المبلَّغ ويعيد ما يدخل الوجهة الآن فوق ما دخل من قبل.</summary>
    internal decimal SetReceived(decimal reported)
    {
        Received = reported;
        var entering = Math.Min(reported, Dispatched) - Entered;
        Entered += entering;
        return entering;
    }
}

// طلب المخزون: المندوب يطلب ← أمين المستودع يحمّل (ينشئ تحويل تحميل) أو يرفض بسبب.
