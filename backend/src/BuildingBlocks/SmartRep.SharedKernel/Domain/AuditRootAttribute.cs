namespace SmartRep.SharedKernel.Domain;

/// <summary>
/// جذر الكيان التابع في سجل التدقيق حين يتبع أكثر من كيان (ربط المستخدم بدوره يتبع المستخدم والدور). الجذر يُستنتج
/// تلقائياً من العلاقة التي يملك بها الأب أبناءه؛ وهذه العلامة للحالات التي لا يُحسم فيها، واختبار المعمارية يطلبها.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AuditRootAttribute(Type root) : Attribute
{
    public Type Root { get; } = root;
}
