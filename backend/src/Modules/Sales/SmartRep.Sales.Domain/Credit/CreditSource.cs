namespace SmartRep.Sales.Domain.Credit;

/// <summary>من أين جاء الرصيد الذي قيس عليه الحد الائتماني للفاتورة (F7.5، D7.3).</summary>
public enum CreditSource
{
    /// <summary>فاتورة نقدية: لا فحص ائتماني.</summary>
    None = 0,

    /// <summary>الرصيد اللحظي من الـ ERP + المستندات المحلية غير المنعكسة فيه.</summary>
    Live = 1,

    /// <summary>آخر رصيد مسحوب (أحدث من 24 ساعة) لتعذّر اللحظي: علامة على الفاتورة + غير المنعكس فيه.</summary>
    Cached = 2,

    /// <summary>لا ERP للعميل (غير مربوط بعد) أو للبيئة: الذمة المحلية وحدها هي الرصيد.</summary>
    Local = 3,
}
