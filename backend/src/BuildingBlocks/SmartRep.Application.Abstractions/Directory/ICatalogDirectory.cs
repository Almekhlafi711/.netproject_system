namespace SmartRep.Application.Abstractions.Directory;

/// <summary>قائمة أسعار كما تحتاجها الوحدات الأخرى.</summary>
public sealed record DirectoryPriceList(Guid Id, string Code, string Name, bool IsActive, bool IsDefault);

/// <summary>صنف كما تحتاجه الوحدات الأخرى (المخزون، المبيعات) مع تكلفته المعيارية الحالية.</summary>
public sealed record DirectoryProduct(Guid Id, string Code, string Name, string Category, string Unit, int PackSize, decimal StandardCost, bool IsActive);

/// <summary>سعر صنف في قائمة أسعار: سعر البيع وحده الأدنى (BR-05) ونسبة ضريبته وتكلفته المعيارية الحالية (BR-15).</summary>
public sealed record DirectoryPrice(
    Guid ProductId, string Code, string Name, string Category, string Unit, int PackSize, decimal Price, decimal MinPrice, decimal TaxRate, decimal StandardCost);

/// <summary>قاعدة خصم كمي سارية (FR-04). Target: AllProducts أو Category أو Product.</summary>
public sealed record DirectoryDiscountRule(Guid Id, string Name, string Target, string? Category, Guid? ProductId, decimal MinQuantity, decimal DiscountPercent);

/// <summary>
/// دليل المنتجات والأسعار: عقد بين الوحدات. العميل يُربط بقائمة أسعار (FR-02)،
/// فتتحقق وحدة العملاء من وجودها عبر هذه الواجهة لا عبر جداول catalog. تنفّذها وحدة Catalog.
/// </summary>
public interface ICatalogDirectory
{
    Task<DirectoryPriceList?> GetPriceListAsync(Guid priceListId, CancellationToken cancellationToken);

    /// <summary>
    /// قوائم أسعار الشركة كلها، النشطة والموقوفة، دون مرشح النطاق: لمزامنة العملاء التي تعمل بلا مستخدم وتربط العميل بقائمته
    /// برمزها في الـ ERP.
    /// </summary>
    Task<IReadOnlyList<DirectoryPriceList>> GetCompanyPriceListsAsync(Guid companyId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, string>> GetPriceListNamesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    Task<IReadOnlyList<DirectoryProduct>> GetProductsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>
    /// أسعار الأصناف النشطة في قائمة الأسعار المحددة (أو القائمة الافتراضية إن لم تُحدد أو لم تكن سارية في التاريخ).
    /// <paramref name="productIds"/> فارغة = كل أصناف القائمة.
    /// </summary>
    Task<(DirectoryPriceList? List, IReadOnlyList<DirectoryPrice> Prices)> GetPricesAsync(
        Guid? priceListId, IReadOnlyCollection<Guid>? productIds, DateOnly date, CancellationToken cancellationToken);

    /// <summary>قواعد الخصم الكمي النشطة السارية في التاريخ.</summary>
    Task<IReadOnlyList<DirectoryDiscountRule>> GetDiscountRulesAsync(DateOnly date, CancellationToken cancellationToken);
}
