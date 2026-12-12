namespace SmartRep.Application.Abstractions.Integration.Contracts;

/// <summary>
/// الرصيد اللحظي لعميل (<c>GET /accounting/v1/customer-balances/{customerExternalId}</c>، D7.3): يُطلب عند البيع الآجل
/// واعتماده بمهلة قصيرة.
/// </summary>
public sealed record CustomerBalanceReading(string CustomerExternalId, decimal Balance, DateTime AsOfUtc);
