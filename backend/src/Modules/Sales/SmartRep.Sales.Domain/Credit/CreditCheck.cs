namespace SmartRep.Sales.Domain.Credit;

/// <summary>لقطة مصدر الرصيد الائتماني وقت البيع: المصدر، والرصيد يشمل ما رحّله الـ ERP حتى <paramref name="AsOfUtc"/>.</summary>
/// <param name="Source">المصدر.</param>
/// <param name="AsOfUtc">وقت الرصيد في الـ ERP؛ فارغ للمحلي.</param>
public sealed record CreditCheck(CreditSource Source, DateTime? AsOfUtc);
