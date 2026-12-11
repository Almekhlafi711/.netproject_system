using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Documents;

public enum RequestStatus
{
    Submitted = 0,
    Loaded = 1,
    Rejected = 2,
    Cancelled = 3,
}
