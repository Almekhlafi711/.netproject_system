namespace SmartRep.SharedKernel.Domain;

/// <summary>
/// يُخرج كياناً أو خاصية من سجل التدقيق بسبب مكتوب. كل كيان في Domain يُدقَّق تلقائياً (إضافته وتعديله وحذفه، بجذره)
/// ما لم يحمل هذه العلامة، واختبار المعمارية يفشل لأي علامة بلا سبب، فلا يخرج شيء من السجل بصمت.
/// على الخاصية: قياس يتغير مع كل استخدام (كعدّاد الطلبات) ولا يُعد تعديلاً، فيُسمح بتحديثه مباشرة في القاعدة.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Property, Inherited = false)]
public sealed class NotAuditedAttribute(string reason) : Attribute
{
    public string Reason { get; } = reason;
}
