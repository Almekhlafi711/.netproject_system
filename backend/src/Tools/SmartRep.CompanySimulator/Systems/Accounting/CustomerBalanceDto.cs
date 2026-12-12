namespace SmartRep.CompanySimulator.Systems.Accounting;

/// <summary>الرصيد اللحظي لعميل بصيغة العقد v1 (<c>customer-balances/{customerExternalId}</c>).</summary>
public sealed record CustomerBalanceDto(string CustomerExternalId, decimal Balance, DateTime AsOfUtc);
