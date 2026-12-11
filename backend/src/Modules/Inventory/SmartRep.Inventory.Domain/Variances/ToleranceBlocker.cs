namespace SmartRep.Inventory.Domain.Variances;

/// <summary>سبب منع التسوية الآلية للمستند (كل سبب يحيل المستند كله للسماع والاعتماد).</summary>
public enum ToleranceBlocker
{
    /// <summary>في المستند زيادة: لا تسوية آلية للزيادة أبداً (D5.9).</summary>
    Overage = 0,

    /// <summary>نقص بسبب غير «تالف» أو «مفقود».</summary>
    ReasonNotEligible = 1,

    /// <summary>تكلفة صنف غير معروفة.</summary>
    UnknownCost = 2,

    /// <summary>جولة بعد رفض أو إعادة: الفرق متنازع عليه.</summary>
    Disputed = 3,

    /// <summary>نسبة صنف فوق الحد.</summary>
    LinePercent = 4,

    /// <summary>قيمة صنف فوق الحد.</summary>
    LineValue = 5,

    /// <summary>قيمة فروق المستند فوق سقفه.</summary>
    DocumentValue = 6,

    /// <summary>التسويات الآلية للمستلم في يوم العمل تتجاوز السقف اليومي بهذا المستند.</summary>
    DailyValue = 7,
}
