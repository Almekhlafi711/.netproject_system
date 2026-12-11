using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Stock;

public enum MovementType
{
    Opening = 0,
    TransferOut = 1,
    TransferIn = 2,
    Sale = 3,
    Return = 4,
    Adjustment = 5,
}
