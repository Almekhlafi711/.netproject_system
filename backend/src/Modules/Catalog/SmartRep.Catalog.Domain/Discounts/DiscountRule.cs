using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Catalog.Domain.Discounts;

/// <summary>على ماذا تنطبق قاعدة الخصم.</summary>
public enum DiscountTarget
{
    AllProducts = 0,
    Category = 1,
    Product = 2,
}

/// <summary>
/// قاعدة خصم كمي (FR-04): «اشترِ 10 كراتين فأكثر من الألبان تحصل على 3%».
/// يطبّقها محرك التسعير تلقائياً عند البيع (S5). أما الخصم اليدوي الذي يمنحه المندوب
/// فمحكوم بحد صلاحيته في السياسات، وما تجاوزه يحتاج اعتماداً (BR-06).
/// </summary>
public sealed class DiscountRule : AuditableAggregateRoot
{
    private DiscountRule(Guid id, Guid companyId)
        : base(id)
    {
        CompanyId = companyId;
        IsActive = true;
    }

    private DiscountRule()
    {
    }

    public Guid CompanyId { get; private set; }

    public string Name { get; private set; } = null!;

    /// <summary>ما تنطبق عليه القاعدة: كل الأصناف، أو فئة، أو صنف بعينه.</summary>
    public DiscountTarget Target { get; private set; }

    public string? Category { get; private set; }

    public Guid? ProductId { get; private set; }

    /// <summary>أقل كمية (بوحدة البيع) في السطر لتطبيق الخصم.</summary>
    public decimal MinQuantity { get; private set; }

    /// <summary>نسبة الخصم المئوية التي تُمنح آلياً عند بلوغ الحد الأدنى للكمية.</summary>
    public decimal DiscountPercent { get; private set; }

    public DateOnly ValidFrom { get; private set; }

    public DateOnly? ValidTo { get; private set; }

    public bool IsActive { get; private set; }

    public static Result<DiscountRule> Create(
        Guid companyId, string name, DiscountTarget target, string? category, Guid? productId,
        decimal minQuantity, decimal discountPercent, DateOnly validFrom, DateOnly? validTo)
    {
        if (validTo is { } to && to < validFrom)
        {
            return CatalogErrors.InvalidValidity;
        }

        // الهدف يجب أن يتطابق مع نوعه: قاعدة على فئة تحتاج الفئة، وعلى صنف تحتاج الصنف
        if ((target == DiscountTarget.Category && string.IsNullOrWhiteSpace(category))
            || (target == DiscountTarget.Product && productId is null))
        {
            return CatalogErrors.DiscountTargetMissing;
        }

        return new DiscountRule(SequentialGuid.New(), companyId)
        {
            Name = name.Trim(),
            Target = target,
            Category = target == DiscountTarget.Category ? category!.Trim() : null,
            ProductId = target == DiscountTarget.Product ? productId : null,
            MinQuantity = minQuantity,
            DiscountPercent = discountPercent,
            ValidFrom = validFrom,
            ValidTo = validTo,
        };
    }

    public void SetActive(bool active) => IsActive = active;

    /// <summary>
    /// غيّر الـ ERP اسم الفئة التي تنطبق عليها القاعدة (والقاعدة تطابق الأصناف باسم فئتها): تتبعه فلا تتوقف بصمت.
    /// </summary>
    public void FollowCategoryRename(string previousName, string newName)
    {
        if (Target == DiscountTarget.Category && Category == previousName)
        {
            Category = newName;
        }
    }
}
