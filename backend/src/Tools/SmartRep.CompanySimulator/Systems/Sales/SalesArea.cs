using System.Globalization;
using SmartRep.CompanySimulator.Contract;

namespace SmartRep.CompanySimulator.Systems.Sales;

/// <summary>سعر صنف في قائمة، والصنف برمزه في مورد الأصناف بمجال المخزون.</summary>
public sealed record PriceDto(string ProductCode, decimal Price);

/// <summary>
/// قائمة أسعار بصيغة العقد v1: سجل واحد بكل أسعارها، فتغيّر سعر صنف يعيدها كاملة. لا حد أدنى فيها: الحد الأدنى
/// والخصم الكمي يضبطهما مدير المبيعات في المنصة (D3.1).
/// </summary>
public sealed record PriceListDto(
    string ExternalId, string Code, string Name, string Currency, DateOnly ValidFrom, DateOnly? ValidTo, bool IsDefault,
    IReadOnlyList<PriceDto> Prices, bool IsActive, DateTime ModifiedAtUtc);

/// <summary>تعديل يجريه «مسؤول التسعير» على قائمة (إعادة تسمية، جعلها الافتراضية، إيقاف) أو إضافتها.</summary>
public sealed record PriceListChange(string? Name, bool? IsDefault, bool? IsActive);

/// <summary>سعر جديد لصنف في قائمة.</summary>
public sealed record PriceChange(decimal Price);

/// <summary>
/// بيانات مجال المبيعات في الـ ERP المحاكي: ثلاث قوائم كما كانت تُزرع في المنصة، الجملة أساس (الافتراضية)، والتجزئة +8%،
/// والسوبرماركت +4%، لكل أصناف <see cref="DemoCatalog"/>.
/// </summary>
public sealed class SalesStore
{
    private static readonly (string Code, string Name, decimal Markup, bool IsDefault)[] Lists =
    [
        ("WHL", "أسعار الجملة", 0m, true),
        ("RTL", "أسعار التجزئة", 8m, false),
        ("SPM", "أسعار السوبرماركت", 4m, false),
    ];

    public RecordStore<PriceListDto> PriceLists { get; } = new(
        Lists.Select((l, i) => new PriceListDto(
            (i + 1).ToString(CultureInfo.InvariantCulture), l.Code, l.Name, "YER", new DateOnly(DateTime.UtcNow.Year, 1, 1), ValidTo: null,
            l.IsDefault, DemoCatalog.Items.Select(p => new PriceDto(p.Code, Math.Round(p.Wholesale * (1 + (l.Markup / 100)), 0))).ToList(),
            IsActive: true, DemoCatalog.Origin.AddMinutes(50 + i))),
        l => l.Code,
        DemoCatalog.Origin.AddMinutes(50 + Lists.Length));
}

/// <summary>مسارات مجال المبيعات: <c>/sales/v1/price-lists</c> بترقيم «ما تغيّر».</summary>
public static class SalesArea
{
    public static void Map(RouteGroupBuilder sales, RouteGroupBuilder control)
    {
        sales.MapGet("price-lists", (DateTime? changedSince, string? cursor, int? limit, SalesStore store) =>
                ChangeFeed.Respond(store.PriceLists.Items, l => l.ModifiedAtUtc, l => l.ExternalId, changedSince, cursor, limit))
            .WithName("GetPriceLists")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithSummary("قوائم الأسعار بأسعار أصنافها");

        control.MapPut("sales/price-lists/{code}", (string code, PriceListChange change, SalesStore store) =>
                Results.Ok(store.PriceLists.ChangeOrAdd(
                    code,
                    (l, at) => l with
                    {
                        Name = change.Name ?? l.Name,
                        IsDefault = change.IsDefault ?? l.IsDefault,
                        IsActive = change.IsActive ?? l.IsActive,
                        ModifiedAtUtc = at,
                    },
                    (n, at) => new PriceListDto(
                        n.ToString(CultureInfo.InvariantCulture), code.ToUpperInvariant(), change.Name ?? code, "YER",
                        new DateOnly(DateTime.UtcNow.Year, 1, 1), ValidTo: null, change.IsDefault ?? false, [], change.IsActive ?? true, at))))
            .WithSummary("محاكاة تعديل مسؤول التسعير لقائمة أو إضافتها فارغة (إعادة تسمية، الافتراضية، إيقاف)");

        control.MapPut("sales/price-lists/{code}/prices/{productCode}", (string code, string productCode, PriceChange change, SalesStore store) =>
                store.PriceLists.Change(code, (l, at) => l with
                {
                    Prices = l.Prices.Any(p => string.Equals(p.ProductCode, productCode, StringComparison.OrdinalIgnoreCase))
                        ? [.. l.Prices.Select(p => string.Equals(p.ProductCode, productCode, StringComparison.OrdinalIgnoreCase) ? p with { Price = change.Price } : p)]
                        : [.. l.Prices, new PriceDto(productCode.ToUpperInvariant(), change.Price)],
                    ModifiedAtUtc = at,
                }) is { } list ? Results.Ok(list) : Results.NotFound())
            .WithSummary("محاكاة تغيير سعر صنف في قائمة أو إضافته (يعيد القائمة كاملة في المزامنة التالية)");
    }
}
