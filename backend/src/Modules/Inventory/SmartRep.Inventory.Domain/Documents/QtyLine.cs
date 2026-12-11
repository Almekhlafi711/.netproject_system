using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Documents;

/// <summary>سطر كمية مدخل (صنف + كمية).</summary>
public sealed record QtyLine(Guid ProductId, decimal Quantity);

// التحويل: خروج من المصدر ← «في الطريق» (مسؤولية) ← استلام في الوجهة، مطابق أو بفروق تحتاج اعتماداً.
