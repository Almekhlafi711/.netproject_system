using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Catalog.Domain.Products;

/// <summary>
/// بيانات الصنف كما يملكها الـ ERP. اسم الفئة من نسخة الفئات (الصنف يرد برمزها)، ويكون الرمز نفسه إن لم تصل الفئة بعد.
/// </summary>
public sealed record ProductSourceData(
    string Code, string Name, string? Barcode, string? CategoryCode, string CategoryName, string? Brand, string Unit, int PackSize,
    decimal UnitCost, DateTime? UnitCostChangedAtUtc, decimal TaxRate, bool IsActive);

/// <summary>
/// المنتج (FR-04): نسخة قراءة من مجال المخزون في الـ ERP (ADR-0009). لا يُنشأ ولا يُعدَّل ولا يُوقف في المنصة، ولا يُحذف.
/// تكلفته المعيارية (تكلفة الوحدة في الـ ERP) أساس «تكلفة البضاعة المباعة» في محرك الربحية، وتُثبَّت على سطر الفاتورة لحظة
/// البيع (BR-15)، فتغيّرها لاحقاً لا يغيّر ربحية المبيعات السابقة.
/// </summary>
public sealed class Product : AuditableAggregateRoot, IExternallyOwned
{
    public const int CodeMaxLength = 30;
    public const int NameMaxLength = 200;
    public const int CategoryMaxLength = 80;
    public const int MaxPackSize = 10_000;

    /// <summary>اسم الفئة لصنف لا فئة له في الـ ERP.</summary>
    public const string Uncategorized = "غير مصنف";

    private Product(Guid id, Guid companyId)
        : base(id)
    {
        CompanyId = companyId;
    }

    private Product()
    {
    }

    public Guid CompanyId { get; private set; }

    /// <summary>رمز الصنف (SKU) في الـ ERP، فريد داخل الشركة.</summary>
    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    /// <summary>الباركود المطبوع على العبوة للبحث السريع بالماسح.</summary>
    public string? Barcode { get; private set; }

    /// <summary>رمز الفئة في الـ ERP (ثابت، تُبنى عليه أهداف المزيج).</summary>
    public string? CategoryCode { get; private set; }

    /// <summary>اسم الفئة للعرض والتجميع في الربحية؛ يتبع اسمها في الـ ERP.</summary>
    public string Category { get; private set; } = null!;

    /// <summary>العلامة التجارية للصنف.</summary>
    public string? Brand { get; private set; }

    /// <summary>وحدة البيع (كرتون، حبة، علبة...).</summary>
    public string Unit { get; private set; } = null!;

    /// <summary>عدد الحبات في وحدة البيع، لتحويل الكميات في الجرد والتحميل.</summary>
    public int PackSize { get; private set; }

    /// <summary>التكلفة المعيارية لوحدة البيع (تكلفة الوحدة في الـ ERP)، أساس ربحية الصنف. لا يراها المندوب.</summary>
    public decimal StandardCost { get; private set; }

    /// <summary>متى تغيّرت التكلفة في الـ ERP.</summary>
    public DateTime? StandardCostChangedAtUtc { get; private set; }

    /// <summary>نسبة الضريبة المئوية على الصنف.</summary>
    public decimal TaxRate { get; private set; }

    /// <summary>الموقوف في الـ ERP لا يُباع ولا يُحمَّل، ويبقى في المستندات السابقة وتحليلاتها.</summary>
    public bool IsActive { get; private set; }

    public string? ExternalId { get; private set; }

    public string? SourceSystem { get; private set; }

    public DateTime? SyncedAtUtc { get; private set; }

    public DateTime? SourceModifiedAtUtc { get; private set; }

    public static Result<Product> FromSource(
        Guid companyId, string externalId, string sourceSystem, ProductSourceData data, DateTime sourceModifiedAtUtc, DateTime nowUtc)
    {
        var product = new Product(SequentialGuid.New(), companyId) { IsActive = data.IsActive };
        var applied = product.ApplyFromSource(externalId, sourceSystem, data, sourceModifiedAtUtc, nowUtc);
        return applied.IsFailure ? applied.Error : product;
    }

    /// <summary>
    /// تطبيق نسخة واردة من الـ ERP (أو ربط صنف محلي قائم بمقابله هناك بالرمز، فيبقى معرّفه وكل مبيعاته). النسخة الأقدم من
    /// المحفوظة لا تُطبَّق، والإيقاف هناك يُقبل دائماً.
    /// </summary>
    public Result<SourceChange> ApplyFromSource(
        string externalId, string sourceSystem, ProductSourceData data, DateTime sourceModifiedAtUtc, DateTime nowUtc)
    {
        var code = CatalogCode.Normalize(data.Code);
        if (!CatalogCode.IsValid(code, CodeMaxLength))
        {
            return CatalogErrors.InvalidCode(data.Code);
        }

        if (Invalid(code, data) is { } reason)
        {
            return CatalogErrors.InvalidSourceData(reason);
        }

        if (this.IsLinkedElsewhere(externalId, sourceSystem))
        {
            return CatalogErrors.LinkedElsewhere(Code);
        }

        if (this.HasNewerThan(sourceModifiedAtUtc))
        {
            return SourceChange.Unchanged;
        }

        var wasActive = IsActive;
        var isNew = Code is null;
        ExternalId = externalId;
        SourceSystem = sourceSystem;
        Code = code;
        Name = data.Name.Trim();
        Barcode = CatalogCode.Clean(data.Barcode);
        CategoryCode = data.CategoryCode is null ? null : CatalogCode.Normalize(data.CategoryCode);
        Category = data.CategoryName.Trim();
        Brand = CatalogCode.Clean(data.Brand);
        Unit = data.Unit.Trim();
        PackSize = data.PackSize;
        StandardCost = data.UnitCost;
        StandardCostChangedAtUtc = data.UnitCostChangedAtUtc;
        TaxRate = data.TaxRate;
        IsActive = data.IsActive;
        SourceModifiedAtUtc = sourceModifiedAtUtc;
        SyncedAtUtc = nowUtc;

        return isNew || wasActive == IsActive ? SourceChange.Updated
            : IsActive ? SourceChange.Reactivated
            : SourceChange.Deactivated;
    }

    /// <summary>
    /// اسم الفئة تغيّر في الـ ERP (أو وصلت الفئة بعد أصنافها): يتبعه الصنف دون أن يتغير شيء مما يملكه الـ ERP في سجل الصنف.
    /// </summary>
    public void FollowCategory(string name) => Category = name;

    private static string? Invalid(string code, ProductSourceData data) =>
        string.IsNullOrWhiteSpace(data.Name) || data.Name.Trim().Length > NameMaxLength ? $"اسم الصنف «{code}» فارغ أو أطول من {NameMaxLength} حرفاً"
        : string.IsNullOrWhiteSpace(data.Unit) || data.Unit.Trim().Length > 30 ? $"وحدة الصنف «{code}» فارغة أو أطول من 30 حرفاً"
        : data.PackSize is < 1 or > MaxPackSize ? $"عدد الحبات في وحدة الصنف «{code}» خارج 1–{MaxPackSize}"
        : data.UnitCost < 0 ? $"تكلفة الصنف «{code}» سالبة"
        : data.TaxRate is < 0 or > 100 ? $"ضريبة الصنف «{code}» خارج 0–100"
        : data.CategoryName.Trim().Length is 0 or > CategoryMaxLength ? $"فئة الصنف «{code}» فارغة أو أطول من {CategoryMaxLength} حرفاً"
        : data.CategoryCode?.Trim().Length > CodeMaxLength ? $"رمز فئة الصنف «{code}» أطول من {CodeMaxLength} حرفاً"
        : data.Barcode?.Trim().Length > 50 ? $"باركود الصنف «{code}» أطول من 50 حرفاً"
        : data.Brand?.Trim().Length > 80 ? $"علامة الصنف «{code}» أطول من 80 حرفاً"
        : null;
}
