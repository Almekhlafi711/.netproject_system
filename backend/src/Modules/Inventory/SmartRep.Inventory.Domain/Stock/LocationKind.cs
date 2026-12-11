using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Stock;

public enum LocationKind
{
    Warehouse = 0,
    Van = 1,

    /// <summary>«فروق التحويل» للفرع: تُنسب إليه كميات النقص المعتمد (D5.7)، ولا يُحوَّل منه أو إليه ولا يُجرد.</summary>
    Variance = 2,
}
