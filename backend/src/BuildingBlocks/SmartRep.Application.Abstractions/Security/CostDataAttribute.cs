namespace SmartRep.Application.Abstractions.Security;

/// <summary>
/// حقل تكلفة أو هامش أو قيمة محسوبة بالتكلفة في استجابة (F3.13، قرار بوابة سبرنت 3): لا يُكتب في الاستجابة إلا لمن يملك
/// <see cref="Permissions.Catalog.CostRead"/>، ويظهر في العقد اختيارياً بهذا الوصف. الحذف عند كتابة الاستجابة لا في
/// المعالج، فلا ينساه معالج جديد ولا شاشة ولا تصدير يُبنى منها. يوضع على خاصية السجل: <c>[property: CostData]</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class CostDataAttribute : Attribute;
