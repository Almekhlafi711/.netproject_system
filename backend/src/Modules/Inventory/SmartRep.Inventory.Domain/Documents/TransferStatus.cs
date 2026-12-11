using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Documents;

public enum TransferStatus
{
    InTransit = 0,
    Received = 1,
    PendingVariance = 2,
    Settled = 3,
}
