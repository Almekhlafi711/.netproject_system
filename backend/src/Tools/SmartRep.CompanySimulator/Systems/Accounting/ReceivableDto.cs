namespace SmartRep.CompanySimulator.Systems.Accounting;

/// <summary>رصيد ذمة عميل بصيغة العقد v1 (<c>receivables</c>): المعرّف هو معرّف العميل في مجال العملاء.</summary>
public sealed record ReceivableDto(string ExternalId, decimal Balance, DateTime AsOfUtc, bool IsActive, DateTime ModifiedAtUtc);
