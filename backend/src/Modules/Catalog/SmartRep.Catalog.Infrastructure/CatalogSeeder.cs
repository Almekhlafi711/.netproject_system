using Microsoft.EntityFrameworkCore;
using SmartRep.Catalog.Domain.Discounts;
using SmartRep.Catalog.Domain.PriceLists;
using SmartRep.Catalog.Domain.Products;
using SmartRep.Catalog.Infrastructure.Persistence;

namespace SmartRep.Catalog.Infrastructure;

/// <summary>
/// أصناف وقوائم أسعار تجريبية لشركة توزيع مواد غذائية (بيئة التطوير فقط).
/// آمن للتكرار: لا يزرع شيئاً إن وُجدت أصناف للشركة.
/// </summary>
public sealed class CatalogSeeder(CatalogDbContext db)
{
    // الرمز، الاسم، الفئة، الوحدة، الحبات، التكلفة، سعر الجملة (بالريال)
    private static readonly (string Code, string Name, string Category, string Unit, int Pack, decimal Cost, decimal Wholesale)[] Items =
    [
        ("BEV-001", "مياه معدنية 1.5 لتر", "مياه وعصائر", "كرتون", 6, 1650, 1900),
        ("BEV-002", "مياه معدنية 330 مل", "مياه وعصائر", "كرتون", 24, 2100, 2450),
        ("BEV-003", "عصير مانجو 250 مل", "مياه وعصائر", "كرتون", 24, 4300, 5000),
        ("BEV-004", "عصير برتقال 1 لتر", "مياه وعصائر", "كرتون", 12, 6900, 7900),
        ("BEV-005", "مشروب غازي كولا 330 مل", "مشروبات غازية", "كرتون", 24, 5200, 5900),
        ("BEV-006", "مشروب غازي برتقال 2.25 لتر", "مشروبات غازية", "كرتون", 6, 3900, 4400),
        ("DRY-001", "حليب مجفف 400 غرام", "ألبان", "كرتون", 12, 21500, 23900),
        ("DRY-002", "حليب طويل الأجل 1 لتر", "ألبان", "كرتون", 12, 9800, 11200),
        ("DRY-003", "زبادي 170 غرام", "ألبان", "كرتون", 24, 5300, 6100),
        ("DRY-004", "جبن مثلثات 8 قطع", "ألبان", "كرتون", 24, 14200, 15900),
        ("FOD-001", "أرز بسمتي 5 كجم", "مواد غذائية", "كيس", 1, 7600, 8300),
        ("FOD-002", "سكر 2 كجم", "مواد غذائية", "كرتون", 10, 11900, 12600),
        ("FOD-003", "زيت طبخ 1.8 لتر", "مواد غذائية", "كرتون", 6, 15600, 17200),
        ("FOD-004", "معكرونة 400 غرام", "مواد غذائية", "كرتون", 20, 5600, 6400),
        ("FOD-005", "صلصة طماطم 135 غرام", "مواد غذائية", "كرتون", 48, 6100, 7000),
        ("SNK-001", "بسكويت شاي 80 غرام", "حلويات ووجبات خفيفة", "كرتون", 48, 4200, 5100),
        ("SNK-002", "رقائق بطاطس 30 غرام", "حلويات ووجبات خفيفة", "كرتون", 60, 3500, 4300),
        ("SNK-003", "شوكولاتة بالحليب 45 غرام", "حلويات ووجبات خفيفة", "كرتون", 24, 6400, 7600),
        ("HOM-001", "مسحوق غسيل 3 كجم", "منظفات", "كرتون", 4, 12800, 14300),
        ("HOM-002", "سائل جلي 1 لتر", "منظفات", "كرتون", 12, 6200, 7100),
        ("HOM-003", "مناديل ورقية 200 منديل", "منظفات", "كرتون", 30, 8100, 8600),
    ];

    /// <returns>معرّفات القوائم حسب الرمز (WHL جملة، RTL تجزئة، SPM سوبرماركت).</returns>
    public async Task<IReadOnlyDictionary<string, Guid>> SeedDemoAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var existing = await db.PriceLists.IgnoreQueryFilters()
            .Where(l => l.CompanyId == companyId)
            .ToDictionaryAsync(l => l.Code, l => l.Id, cancellationToken);
        if (existing.Count > 0)
        {
            return existing;
        }

        var products = Items.Select((i, n) => (Item: i, Product: Product.Create(
            companyId, i.Code, i.Name, barcode: $"62810000{n + 1:D5}",
            i.Category, brand: null, i.Unit, i.Pack, i.Cost, taxRate: 0))).ToList();
        db.Products.AddRange(products.Select(p => p.Product));

        // ثلاث قوائم: الجملة أساس، والتجزئة +8%، والسوبرماركت +4%؛ والحد الأدنى 97% من السعر
        var start = new DateOnly(DateTime.UtcNow.Year, 1, 1);
        var lists = new Dictionary<string, Guid>();
        foreach (var (code, name, markup, isDefault) in new[] { ("WHL", "أسعار الجملة", 0m, true), ("RTL", "أسعار التجزئة", 8m, false), ("SPM", "أسعار السوبرماركت", 4m, false) })
        {
            var list = PriceList.Create(companyId, code, name, "YER", start, validTo: null).Value;
            list.SetDefault(isDefault);
            list.SetPrices(products.Select(p =>
            {
                var price = Math.Round(p.Item.Wholesale * (1 + (markup / 100)), 0);
                // الحد الأدنى 90% من السعر: يتسع للخصم الكمي وخصم المندوب (5%) ولخصم أعلى باعتماد، ولا ينزل عنه البيع أبداً (BR-05)
                return new PriceInput(p.Product.Id, price, Math.Round(price * 0.90m, 0));
            }).ToList());
            db.PriceLists.Add(list);
            lists[code] = list.Id;
        }

        db.DiscountRules.Add(DiscountRule.Create(companyId, "خصم كمية الألبان", DiscountTarget.Category, "ألبان", null, 10, 3, start, null).Value);
        db.DiscountRules.Add(DiscountRule.Create(companyId, "عرض المياه الصيفي", DiscountTarget.Product, null, products[0].Product.Id, 20, 5, start, null).Value);
        db.DiscountRules.Add(DiscountRule.Create(companyId, "خصم الطلبيات الكبيرة", DiscountTarget.AllProducts, null, null, 100, 2, start, null).Value);

        await db.SaveChangesAsync(cancellationToken);
        return lists;
    }
}
