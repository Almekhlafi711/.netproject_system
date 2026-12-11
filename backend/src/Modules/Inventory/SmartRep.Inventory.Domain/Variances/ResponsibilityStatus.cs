namespace SmartRep.Inventory.Domain.Variances;

/// <summary>المسؤولية عن الفرق: غير محسومة حتى تنفيذ التسوية المعتمدة (القرار 1).</summary>
public enum ResponsibilityStatus
{
    Undetermined = 0,
    Determined = 1,
}
