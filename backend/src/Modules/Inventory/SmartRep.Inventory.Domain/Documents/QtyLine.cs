using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Documents;

/// <summary>سطر كمية مدخل (صنف + كمية).</summary>
public sealed record QtyLine(Guid ProductId, decimal Quantity);
