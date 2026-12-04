using System.Globalization;
using SmartRep.CompanySimulator.Contract;

namespace SmartRep.CompanySimulator.Systems.Inventory;

/// <summary>فئة أصناف بصيغة العقد v1.</summary>
public sealed record ProductCategoryDto(string ExternalId, string Code, string Name, bool IsActive, DateTime ModifiedAtUtc);

/// <summary>صنف بصيغة العقد v1: برمز فئته وتكلفة وحدته (السعر في قوائم الأسعار بمجال المبيعات).</summary>
public sealed record ProductDto(
    string ExternalId, string Code, string Name, string? Barcode, string? CategoryCode, string? Brand, string Unit, int PackSize,
    decimal UnitCost, DateTime? UnitCostChangedAtUtc, decimal TaxRate, bool IsActive, DateTime ModifiedAtUtc);

/// <summary>تعديل يجريه «أمين المخزون» على فئة أو إضافتها.</summary>
public sealed record ProductCategoryChange(string? Name, bool? IsActive);

/// <summary>
/// تعديل يجريه «أمين المخزون» على صنف (إعادة تسمية، نقل فئة، تكلفة جديدة، ضريبة، إيقاف) أو إضافته. الصنف الجديد بلا
/// وحدة أو عبوة يأخذ «كرتون» وحبة واحدة.
/// </summary>
public sealed record ProductChange(
    string? Name, string? CategoryCode, decimal? UnitCost, decimal? TaxRate, bool? IsActive, string? Unit = null, int? PackSize = null);

/// <summary>بيانات مجال المخزون في الـ ERP المحاكي: الفئات والأصناف التجريبية (<see cref="DemoCatalog"/>).</summary>
public sealed class InventoryStore
{
    public RecordStore<ProductCategoryDto> Categories { get; } = new(
        DemoCatalog.Categories.Select((c, i) => new ProductCategoryDto(
            (11 + i).ToString(CultureInfo.InvariantCulture), c.Code, c.Name, true, DemoCatalog.Origin.AddMinutes(10 + i))),
        c => c.Code,
        DemoCatalog.Origin.AddMinutes(10 + DemoCatalog.Categories.Length));

    public RecordStore<ProductDto> Products { get; } = new(
        DemoCatalog.Items.Select((p, i) => new ProductDto(
            (1001 + i).ToString(CultureInfo.InvariantCulture), p.Code, p.Name,
            Barcode: $"62810000{(i + 1).ToString("D5", CultureInfo.InvariantCulture)}", p.CategoryCode, Brand: null, p.Unit, p.PackSize,
            p.Cost, DemoCatalog.Origin, TaxRate: 0, IsActive: true, DemoCatalog.Origin.AddMinutes(20 + i))),
        p => p.Code,
        DemoCatalog.Origin.AddMinutes(20 + DemoCatalog.Items.Length));
}

/// <summary>مسارات مجال المخزون: <c>/inventory/v1/product-categories</c> و<c>/inventory/v1/products</c> بترقيم «ما تغيّر».</summary>
public static class InventoryArea
{
    public static void Map(RouteGroupBuilder inventory, RouteGroupBuilder control)
    {
        inventory.MapGet("product-categories", (DateTime? changedSince, string? cursor, int? limit, InventoryStore store) =>
                ChangeFeed.Respond(store.Categories.Items, c => c.ModifiedAtUtc, c => c.ExternalId, changedSince, cursor, limit))
            .WithName("GetProductCategories")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithSummary("فئات الأصناف");

        inventory.MapGet("products", (DateTime? changedSince, string? cursor, int? limit, InventoryStore store) =>
                ChangeFeed.Respond(store.Products.Items, p => p.ModifiedAtUtc, p => p.ExternalId, changedSince, cursor, limit))
            .WithName("GetProducts")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithSummary("الأصناف برموز فئاتها وتكلفة وحداتها");

        control.MapPut("inventory/product-categories/{code}", (string code, ProductCategoryChange change, InventoryStore store) =>
                Results.Ok(store.Categories.ChangeOrAdd(
                    code,
                    (c, at) => c with
                    {
                        Name = change.Name ?? c.Name,
                        IsActive = change.IsActive ?? c.IsActive,
                        ModifiedAtUtc = at,
                    },
                    (n, at) => new ProductCategoryDto(
                        (10 + n).ToString(CultureInfo.InvariantCulture), code.ToUpperInvariant(), change.Name ?? code, change.IsActive ?? true, at))))
            .WithSummary("محاكاة تعديل أمين المخزون لفئة أو إضافتها (إعادة تسمية، إيقاف)");

        control.MapPut("inventory/products/{code}", (string code, ProductChange change, InventoryStore store) =>
                Results.Ok(store.Products.ChangeOrAdd(
                    code,
                    (p, at) => p with
                    {
                        Name = change.Name ?? p.Name,
                        CategoryCode = change.CategoryCode ?? p.CategoryCode,
                        Unit = change.Unit ?? p.Unit,
                        PackSize = change.PackSize ?? p.PackSize,
                        UnitCost = change.UnitCost ?? p.UnitCost,
                        UnitCostChangedAtUtc = change.UnitCost is { } cost && cost != p.UnitCost ? at : p.UnitCostChangedAtUtc,
                        TaxRate = change.TaxRate ?? p.TaxRate,
                        IsActive = change.IsActive ?? p.IsActive,
                        ModifiedAtUtc = at,
                    },
                    (n, at) => new ProductDto(
                        (1000 + n).ToString(CultureInfo.InvariantCulture), code.ToUpperInvariant(), change.Name ?? code, Barcode: null,
                        change.CategoryCode, Brand: null, change.Unit ?? "كرتون", change.PackSize ?? 1, change.UnitCost ?? 0,
                        change.UnitCost is null ? null : at, change.TaxRate ?? 0, change.IsActive ?? true, at))))
            .WithSummary("محاكاة تعديل أمين المخزون لصنف أو إضافته (إعادة تسمية، نقل فئة، تكلفة جديدة، ضريبة، إيقاف)");
    }
}
