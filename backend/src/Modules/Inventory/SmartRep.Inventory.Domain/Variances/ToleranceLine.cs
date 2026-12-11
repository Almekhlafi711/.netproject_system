namespace SmartRep.Inventory.Domain.Variances;

/// <summary>سطر صنف في التقييم: المصروف في هذا التحويل والمبلَّغ وسبب النقص وتكلفة الصرف.</summary>
public sealed record ToleranceLine(Guid ProductId, string ProductName, decimal Dispatched, decimal Reported, VarianceReason? Reason, decimal UnitCost);
