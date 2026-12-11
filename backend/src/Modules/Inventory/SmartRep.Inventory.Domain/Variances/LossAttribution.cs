namespace SmartRep.Inventory.Domain.Variances;

/// <summary>إلى أي موقع نُسبت كمية الفرق بالتسوية المعتمدة، في تقرير الفروق والربحية (D5.7).</summary>
public enum LossAttribution
{
    /// <summary>لم يُسوَّ بعد.</summary>
    None = 0,

    /// <summary>النقص على موقع «فروق التحويل» للفرع.</summary>
    TransferVariance = 1,

    /// <summary>زيادة أكد المرسل صرفها: تصحيح من المصدر إلى الوجهة.</summary>
    SourceToDestination = 2,

    /// <summary>زيادة مجهولة المصدر أُثبتت في الوجهة بتكلفة الصرف (القرار 5).</summary>
    Destination = 3,
}
