namespace SmartRep.Inventory.Domain.Documents;

/// <summary>سبب فرق الاستلام (F5.5، D5.7): يحدد المسؤول عن الكمية الناقصة.</summary>
public enum VarianceReason
{
    /// <summary>صُرف أقل مما سُجّل: المسؤول من صرف.</summary>
    ShortDispatched = 0,

    /// <summary>تلف أو فُقد في الطريق: المسؤول من استلم (مندوب السيارة أو أمين المستودع).</summary>
    DamagedOrLost = 1,
}
