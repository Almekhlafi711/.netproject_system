using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Documents;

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

// الجرد: عدّ أعمى (لا يرى العادّ رصيد النظام) ← اعتماد من شخص آخر ← حركة تسوية مستقلة لكل فرق (BR-09).
