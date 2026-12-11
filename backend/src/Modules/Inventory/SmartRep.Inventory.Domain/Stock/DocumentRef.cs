using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Stock;

/// <summary>مرجع المستند الذي سبّب الحركة (BR-09: كل رصيد يُتتبع إلى مستنداته).</summary>
public sealed record DocumentRef(string Kind, Guid Id, string Number);
