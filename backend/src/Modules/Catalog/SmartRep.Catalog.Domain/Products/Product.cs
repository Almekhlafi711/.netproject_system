using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Catalog.Domain.Products;

/// <summary>
/// المنتج (FR-04). تكلفته المعيارية هي أساس احتساب «تكلفة البضاعة المباعة» في محرك الربحية،
/// وتُثبَّت على سطر الفاتورة لحظة البيع (BR-15)، فتغييرها لاحقاً لا يغيّر ربحية المبيعات السابقة.
/// </summary>
public sealed class Product : AuditableAggregateRoot
{
    public const int CodeMaxLength = 30;

    private Product(Guid id, Guid companyId, string code)
        : base(id)
    {
        CompanyId = companyId;
        Code = code;
        IsActive = true;
    }

    private Product()
    {
    }

    public Guid CompanyId { get; private set; }

    /// <summary>رمز الصنف (SKU)، فريد داخل الشركة.</summary>
    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    /// <summary>الباركود المطبوع على العبوة للبحث السريع بالماسح.</summary>
    public string? Barcode { get; private set; }

    /// <summary>الفئة (مشروبات، ألبان، منظفات...). نص حر يُقترح من الفئات الموجودة.</summary>
    public string Category { get; private set; } = null!;

    /// <summary>العلامة التجارية للصنف.</summary>
    public string? Brand { get; private set; }

    /// <summary>وحدة البيع (كرتون، حبة، علبة...).</summary>
    public string Unit { get; private set; } = null!;

    /// <summary>عدد الحبات في وحدة البيع، لتحويل الكميات في الجرد والتحميل.</summary>
    public int PackSize { get; private set; }

    /// <summary>التكلفة المعيارية لوحدة البيع (أساس ربحية الصنف).</summary>
    public decimal StandardCost { get; private set; }

    /// <summary>نسبة الضريبة المئوية على الصنف.</summary>
    public decimal TaxRate { get; private set; }

    public bool IsActive { get; private set; }

    public static Product Create(
        Guid companyId, string code, string name, string? barcode, string category, string? brand,
        string unit, int packSize, decimal standardCost, decimal taxRate)
    {
        var product = new Product(SequentialGuid.New(), companyId, NormalizeCode(code));
        product.Update(name, barcode, category, brand, unit, packSize, standardCost, taxRate);
        return product;
    }

    public void Update(
        string name, string? barcode, string category, string? brand,
        string unit, int packSize, decimal standardCost, decimal taxRate)
    {
        Name = name.Trim();
        Barcode = string.IsNullOrWhiteSpace(barcode) ? null : barcode.Trim();
        Category = category.Trim();
        Brand = string.IsNullOrWhiteSpace(brand) ? null : brand.Trim();
        Unit = unit.Trim();
        PackSize = packSize;
        StandardCost = standardCost;
        TaxRate = taxRate;
    }

    /// <summary>الإيقاف لا يحذف الصنف: تبقى مبيعاته السابقة وتحليلاته، لكنه لا يظهر في البيع الجديد.</summary>
    public void SetActive(bool active) => IsActive = active;

    public static string NormalizeCode(string code) => code.Trim().ToUpperInvariant();
}
