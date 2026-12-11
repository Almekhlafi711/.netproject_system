using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Stock;

/// <summary>صنف كما يُثبَّت على الحركة (لقطة الاسم والتكلفة لحظة الحركة).</summary>
public sealed record ProductRef(Guid Id, string Code, string Name, decimal UnitCost);
