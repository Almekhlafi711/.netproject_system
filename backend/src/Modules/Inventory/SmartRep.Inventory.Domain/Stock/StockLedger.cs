using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Stock;

/// <summary>
/// دفتر المخزون: الطريق الوحيد لتغيير الأرصدة. يُنشئ الحركة ويحدّث الرصيد معاً، ولا يقبل حركة تجعل الرصيد سالباً أياً كان
/// نوعها (والقاعدة نفسها ترفض السالب، F5.3).
/// </summary>
public static class StockLedger
{
    public static Result<StockMovement> Post(
        StockLocation location, StockBalance balance, ProductRef product, decimal quantity, MovementType type,
        DocumentRef doc, DateTime nowUtc, Guid? byId, string byName, Guid? responsibleId = null, string? responsibleName = null)
    {
        if (quantity < 0 && balance.Quantity + quantity < 0)
        {
            return InventoryErrors.InsufficientStock(product.Name, balance.Quantity, -quantity);
        }

        var movement = StockMovement.Create(location, product, quantity, type, doc, nowUtc, byId, byName, balance.Quantity + quantity, responsibleId, responsibleName);
        balance.Apply(movement);
        return movement;
    }
}
