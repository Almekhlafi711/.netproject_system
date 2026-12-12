using SmartRep.Sales.Domain.Credit;

namespace SmartRep.Sales.Application.Shared;

/// <summary>
/// أساس الرصيد الائتماني للعميل (F7.5): من أين جاء، وقيمته في الـ ERP ووقتها هناك، ومتى تأكد آخر مرة. يُحسم قبل معاملة البيع
/// (قد يتطلب طلباً إلى الـ ERP)، ثم يُضاف إليه داخل المعاملة تحت القفل ما لم ينعكس فيه من مستندات المنصة.
/// </summary>
/// <param name="Source">لحظي أو محفوظ أو محلي.</param>
/// <param name="ErpBalance">الرصيد في الـ ERP؛ فارغ للمحلي.</param>
/// <param name="AsOfUtc">الرصيد يشمل ما رحّله الـ ERP حتى هذا الوقت؛ فارغ للمحلي.</param>
/// <param name="ConfirmedAtUtc">متى سُحب أو تأكد آخر مرة؛ فارغ للمحلي.</param>
public sealed record CreditBase(CreditSource Source, decimal? ErpBalance, DateTime? AsOfUtc, DateTime? ConfirmedAtUtc)
{
    public static readonly CreditBase Local = new(CreditSource.Local, null, null, null);

    public CreditCheck Check => new(Source, AsOfUtc);
}
