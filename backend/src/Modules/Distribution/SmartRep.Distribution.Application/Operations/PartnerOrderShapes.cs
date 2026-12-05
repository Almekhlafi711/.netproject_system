
namespace SmartRep.Distribution.Application.Operations;

// طلب الطلبية ونتيجتها: تشتركان بين المعاينة والإدخال

public sealed record OrderLineRequest(Guid ProductId, decimal Quantity);

public sealed record OrderResult(Guid Id, string? Number, string Status, decimal Total, decimal Exposure, decimal CreditLimit);
