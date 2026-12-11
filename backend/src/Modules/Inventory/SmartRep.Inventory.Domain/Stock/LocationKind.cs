using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Stock;

public enum LocationKind
{
    /// <summary>مستودع الفرع.</summary>
    Warehouse = 0,
    /// <summary>سيارة مندوب (مخزون متحرك).</summary>
    Van = 1,

    /// <summary>«فروق التحويل» في الفرع: تحمل فروق الاستلام المعتمدة باسم المسؤول عنها، فلا كمية بلا مالك (F5.5).</summary>
    Variance = 2,
}
