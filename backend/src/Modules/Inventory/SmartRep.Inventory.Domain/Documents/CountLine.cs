using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Documents;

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
