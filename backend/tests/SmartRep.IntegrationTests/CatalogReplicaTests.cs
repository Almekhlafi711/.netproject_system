using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SmartRep.Integration.Application.Sync;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// F3.3 وF3.4 (ADR-0009): الفئات والأصناف نسخة من مجال المخزون، وقوائم الأسعار بأسعارها نسخة من مجال المبيعات، تصل
/// بالمزامنة من المحاكي. لا كتابة لما يملكه الـ ERP؛ والحد الأدنى للسعر وحده محلي لمدير المبيعات (D3.1)، فإن خفّض الـ ERP
/// السعر تحته نُبِّه وعومل الحد بالسعر. والتكلفة لا تظهر للمندوب.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class CatalogReplicaTests(SmartRepApiFactory factory)
{
    private sealed record Page<T>(List<T> Items, int TotalCount);

    private sealed record ProductItem(
        Guid Id, string Code, string Name, string Category, string? CategoryCode, decimal? StandardCost, decimal? DefaultPrice,
        bool IsActive, string? SourceSystem, DateTime? SyncedAtUtc);

    private sealed record CategoryItem(string Code, string Name, bool IsActive, int Count);

    private sealed record PriceListItem(Guid Id, string Code, string Name, bool IsDefault, bool IsActive, int LinesCount, string? SourceSystem);

    private sealed record PriceLine(Guid ProductId, string ProductCode, decimal Price, decimal MinPrice);

    private sealed record PriceListDetail(PriceListItem Header, List<PriceLine> Lines);

    private sealed record Alert(string Kind, string Title);

    private sealed record Feed(int Unread, List<Alert> Items);

    private static readonly string[] DemoCodes =
    [
        "BEV-001", "BEV-002", "BEV-003", "BEV-004", "BEV-005", "BEV-006", "DRY-001", "DRY-002", "DRY-003", "DRY-004", "FOD-001",
        "FOD-002", "FOD-003", "FOD-004", "FOD-005", "SNK-001", "SNK-002", "SNK-003", "HOM-001", "HOM-002", "HOM-003",
    ];

    [Fact]
    public async Task Products_ComeFromTheErp_SyncingTwiceKeepsOneCopy_AndThePlatformCannotWriteThem()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");

        // الأصناف التجريبية برموزها من مجال المخزون، بفئاتها من الـ ERP (رمزاً واسماً)
        var products = await AllProductsAsync(manager, ct);
        foreach (var code in DemoCodes)
        {
            products.Count(p => p.Code == code).ShouldBe(1, code);
        }

        products.Where(p => DemoCodes.Contains(p.Code)).ShouldAllBe(p => p.SourceSystem == "inventory" && p.SyncedAtUtc != null);
        var water = products.Single(p => p.Code == "BEV-001");
        (water.CategoryCode, water.Category, water.StandardCost).ShouldBe(("WATER", "مياه وعصائر", 1650m));
        var categories = (await manager.GetFromJsonAsync<List<CategoryItem>>("/api/v1/catalog/products/categories", ct))!;
        categories.ShouldContain(c => c.Code == "DAIRY" && c.Name == "ألبان" && c.Count == 4);

        // معيار القبول: المزامنة مرتين لا تكرر صنفاً ولا تغيّر شيئاً
        foreach (var feed in new[] { SyncFeedCatalog.Names.ProductCategories, SyncFeedCatalog.Names.Products })
        {
            for (var i = 0; i < 2; i++)
            {
                var run = await factory.SyncAsync(feed, ct);
                (run.Created, run.Failed).ShouldBe((0, 0), feed);
            }
        }

        var again = await AllProductsAsync(manager, ct);
        again.Count.ShouldBe(products.Count);
        foreach (var code in DemoCodes)
        {
            again.Count(p => p.Code == code).ShouldBe(1, code);
        }

        // لا إنشاء ولا تعديل ولا إيقاف للأصناف من المنصة
        ((int)(await manager.PostAsJsonAsync("/api/v1/catalog/products", new { code = "NEW-1", name = "صنف" }, ct)).StatusCode).ShouldBeOneOf(404, 405);
        ((int)(await manager.PutAsJsonAsync($"/api/v1/catalog/products/{water.Id}", new { name = "تعديل" }, ct)).StatusCode).ShouldBeOneOf(404, 405);
        ((int)(await manager.PutAsJsonAsync($"/api/v1/catalog/products/{water.Id}/active", new { active = false }, ct)).StatusCode).ShouldBeOneOf(404, 405);
    }

    [Fact]
    public async Task SalesRep_SeesProductsAndPrices_WithoutCost()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep1");
        var manager = await factory.CreateClientForAsync("salesmgr");

        // معيار القبول: قائمة المندوب بلا تكلفة ولا هامش (ولا ما يُشتق منهما)
        var products = await rep.GetFromJsonAsync<JsonElement>("/api/v1/catalog/products?pageSize=200", ct);
        var items = products.GetProperty("items").EnumerateArray().ToList();
        items.ShouldNotBeEmpty();
        items.ShouldAllBe(p => p.GetProperty("standardCost").ValueKind == JsonValueKind.Null
                               && p.GetProperty("marginPercent").ValueKind == JsonValueKind.Null);
        items.ShouldContain(p => p.GetProperty("defaultPrice").ValueKind == JsonValueKind.Number);

        var stats = await rep.GetFromJsonAsync<JsonElement>("/api/v1/catalog/products/stats", ct);
        stats.GetProperty("averageMargin").ValueKind.ShouldBe(JsonValueKind.Null);
        stats.GetProperty("lowMargin").ValueKind.ShouldBe(JsonValueKind.Null);

        var lists = await rep.GetFromJsonAsync<JsonElement>("/api/v1/catalog/price-lists", ct);
        lists.EnumerateArray().ShouldAllBe(l => l.GetProperty("averageMargin").ValueKind == JsonValueKind.Null);
        var wholesale = lists.EnumerateArray().Single(l => l.GetProperty("code").GetString() == "WHL").GetProperty("id").GetGuid();
        var detail = await rep.GetFromJsonAsync<JsonElement>($"/api/v1/catalog/price-lists/{wholesale}", ct);
        detail.GetProperty("lines").EnumerateArray().ShouldAllBe(l => l.GetProperty("standardCost").ValueKind == JsonValueKind.Null
                                                                      && l.GetProperty("marginPercent").ValueKind == JsonValueKind.Null
                                                                      && l.GetProperty("belowCost").ValueKind == JsonValueKind.Null
                                                                      && l.GetProperty("price").ValueKind == JsonValueKind.Number);

        // ومن يملك الربحية يراها
        var managed = await manager.GetFromJsonAsync<JsonElement>("/api/v1/catalog/products?pageSize=200", ct);
        managed.GetProperty("items").EnumerateArray().ShouldAllBe(p => p.GetProperty("standardCost").ValueKind == JsonValueKind.Number);
    }

    [Fact]
    public async Task ErpChanges_Arrive_ACategoryRenameFollowsItsProducts_AndALocalProductIsLinkedByCode()
    {
        var ct = TestContext.Current.CancellationToken;
        var companyId = await factory.CompanyIdAsync(ct);
        var manager = await factory.CreateClientForAsync("salesmgr");

        // صنف محلي قديم (قبل الربط بالـ ERP) بالرمز نفسه لصنف سيضيفه أمين المخزون هناك
        var localId = Guid.NewGuid();
        await ErpSync.ExecuteSqlAsync(
            $"""
            INSERT INTO catalog.Products (Id, CompanyId, Code, Name, Category, Unit, PackSize, StandardCost, TaxRate, IsActive, IsDeleted, CreatedAtUtc)
            VALUES ('{localId}', '{companyId}', N'TST-LNK', N'صنف محلي', N'محلي', N'حبة', 1, 100, 0, 1, 0, SYSUTCDATETIME())
            """, ct);

        await factory.ErpChangeAsync("inventory/product-categories/TSTC", new { name = "فئة اختبار" }, ct);
        await factory.ErpChangeAsync("inventory/products/TST-LNK", new { name = "صنف مربوط", categoryCode = "TSTC", unit = "كرتون", packSize = 6, unitCost = 900m }, ct);
        await factory.SyncAsync(SyncFeedCatalog.Names.ProductCategories, ct);
        await factory.SyncAsync(SyncFeedCatalog.Names.Products, ct);

        var linked = (await AllProductsAsync(manager, ct)).Single(p => p.Code == "TST-LNK");
        (linked.Id, linked.Name, linked.CategoryCode, linked.Category, linked.StandardCost, linked.SourceSystem)
            .ShouldBe((localId, "صنف مربوط", "TSTC", "فئة اختبار", 900m, "inventory"));

        // إعادة تسمية الفئة في الـ ERP تصل إلى أصنافها، وتكلفة جديدة تصل إلى الصنف
        await factory.ErpChangeAsync("inventory/product-categories/TSTC", new { name = "فئة اختبار معدّلة" }, ct);
        await factory.ErpChangeAsync("inventory/products/TST-LNK", new { unitCost = 950m }, ct);
        await factory.SyncAsync(SyncFeedCatalog.Names.ProductCategories, ct);
        await factory.SyncAsync(SyncFeedCatalog.Names.Products, ct);

        var renamed = (await AllProductsAsync(manager, ct)).Single(p => p.Code == "TST-LNK");
        (renamed.Category, renamed.StandardCost).ShouldBe(("فئة اختبار معدّلة", 950m));

        // والإيقاف هناك يوقفه هنا ولا يحذفه
        await factory.ErpChangeAsync("inventory/products/TST-LNK", new { isActive = false }, ct);
        (await factory.SyncAsync(SyncFeedCatalog.Names.Products, ct)).Deactivated.ShouldBe(1);
        (await AllProductsAsync(manager, ct)).Single(p => p.Code == "TST-LNK").IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task ErpPriceBelowTheLocalMinimum_AlertsTheSalesManager_AndTheMinimumFollowsThePrice_D3_1()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");
        var rep = await factory.CreateClientForAsync("rep1");

        // قائمة وصنف جديدان في الـ ERP (لا يمسان بيانات العرض)
        await factory.ErpChangeAsync("inventory/products/TST-PRC", new { name = "صنف تسعير", unitCost = 1000m }, ct);
        await factory.ErpChangeAsync("sales/price-lists/TSTP", new { name = "قائمة اختبار" }, ct);
        await factory.ErpChangeAsync("sales/price-lists/TSTP/prices/TST-PRC", new { price = 1500m }, ct);
        await factory.SyncAsync(SyncFeedCatalog.Names.Products, ct);
        await factory.SyncAsync(SyncFeedCatalog.Names.PriceLists, ct);

        var list = (await manager.GetFromJsonAsync<List<PriceListItem>>("/api/v1/catalog/price-lists", ct))!.Single(l => l.Code == "TSTP");
        (list.Name, list.IsDefault, list.LinesCount, list.SourceSystem).ShouldBe(("قائمة اختبار", false, 1, "sales"));
        var line = (await DetailAsync(manager, list.Id, ct)).Lines.ShouldHaveSingleItem();

        // سعر جديد من الـ ERP بلا حد محلي بعد: الحد هو السعر نفسه (لا بيع دونه بلا اعتماد حتى يضبطه المدير)
        (line.ProductCode, line.Price, line.MinPrice).ShouldBe(("TST-PRC", 1500m, 1500m));

        // الحد الأدنى محلي لمدير المبيعات وحده، ولا يتجاوز السعر (BR-05)
        var minPrices = $"/api/v1/catalog/price-lists/{list.Id}/min-prices";
        (await rep.PutAsJsonAsync(minPrices, new { prices = new[] { new { line.ProductId, minPrice = 1400m } } }, ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await manager.PutAsJsonAsync(minPrices, new { prices = new[] { new { line.ProductId, minPrice = 1600m } } }, ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await manager.PutAsJsonAsync(minPrices, new { prices = new[] { new { line.ProductId, minPrice = 1400m } } }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await DetailAsync(manager, list.Id, ct)).Lines.Single().MinPrice.ShouldBe(1400m);

        // سعر أعلى من الـ ERP لا يمس الحد المحلي
        await factory.ErpChangeAsync("sales/price-lists/TSTP/prices/TST-PRC", new { price = 1550m }, ct);
        await factory.SyncAsync(SyncFeedCatalog.Names.PriceLists, ct);
        (await DetailAsync(manager, list.Id, ct)).Lines.Single().ShouldBe(line with { Price = 1550m, MinPrice = 1400m });

        // معيار القبول: الـ ERP يخفض السعر تحت الحد المحلي، فيُعامل الحد بالسعر ويُنبَّه مدير المبيعات
        await factory.ErpChangeAsync("sales/price-lists/TSTP/prices/TST-PRC", new { price = 1300m }, ct);
        (await factory.SyncAsync(SyncFeedCatalog.Names.PriceLists, ct)).Updated.ShouldBe(1);
        (await DetailAsync(manager, list.Id, ct)).Lines.Single().ShouldBe(line with { Price = 1300m, MinPrice = 1300m });
        await ErpSync.EventuallyAsync(async () => (await manager.GetFromJsonAsync<Feed>("/api/v1/notify/alerts", ct))!
            .Items.Any(a => a.Kind == "catalog.price-below-minimum" && a.Title.Contains("TSTP", StringComparison.Ordinal)), ct);

        // لا إنشاء ولا تعديل للقوائم وأسعارها وافتراضيتها وحالتها من المنصة
        ((int)(await manager.PostAsJsonAsync("/api/v1/catalog/price-lists", new { code = "NEW", name = "قائمة" }, ct)).StatusCode).ShouldBeOneOf(404, 405);
        ((int)(await manager.PutAsJsonAsync($"/api/v1/catalog/price-lists/{list.Id}", new { name = "تعديل" }, ct)).StatusCode).ShouldBeOneOf(404, 405);
        ((int)(await manager.PutAsJsonAsync($"/api/v1/catalog/price-lists/{list.Id}/prices", new { prices = Array.Empty<object>() }, ct)).StatusCode).ShouldBeOneOf(404, 405);
        ((int)(await manager.PostAsync($"/api/v1/catalog/price-lists/{list.Id}/default", null, ct)).StatusCode).ShouldBeOneOf(404, 405);
        ((int)(await manager.PutAsJsonAsync($"/api/v1/catalog/price-lists/{list.Id}/active", new { active = false }, ct)).StatusCode).ShouldBeOneOf(404, 405);
    }

    private static async Task<List<ProductItem>> AllProductsAsync(HttpClient client, CancellationToken ct) =>
        (await client.GetFromJsonAsync<Page<ProductItem>>("/api/v1/catalog/products?pageSize=200", ct))!.Items;

    private static async Task<PriceListDetail> DetailAsync(HttpClient client, Guid id, CancellationToken ct) =>
        (await client.GetFromJsonAsync<PriceListDetail>($"/api/v1/catalog/price-lists/{id}", ct))!;
}
