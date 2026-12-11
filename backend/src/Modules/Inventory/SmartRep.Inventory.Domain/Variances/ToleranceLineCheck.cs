namespace SmartRep.Inventory.Domain.Variances;

/// <summary>حساب صنف واحد بعد تجميع سطوره: النقص والزيادة منفصلين، والنسبة والقيمة، ونتيجة كل حد.</summary>
public sealed record ToleranceLineCheck(
    Guid ProductId, string ProductName, decimal Dispatched, decimal Shortage, decimal Overage, decimal Percent, decimal Value, bool WithinPercent, bool WithinValue);
