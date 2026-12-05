using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using SmartRep.Application.Abstractions.Security;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests.Security;

/// <summary>
/// F3.13 (قرار بوابة سبرنت 3، القرار 3): التكلفة والهامش وما يُشتق منهما لمن يملك <c>catalog.cost.read</c> وحده (المشرف ومدير
/// المبيعات والمدير المالي والمدير العام). والحجب في الخادم: الحقل لا يصل في الاستجابة أصلاً، فلا تكشفه شاشة ولا تصدير.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed partial class CostVisibilityTests(SmartRepApiFactory factory)
{
    [Fact]
    public async Task RepWithInventoryPermission_SeesNoCostInHisVanStock()
    {
        var ct = TestContext.Current.CancellationToken;
        Permissions.DefaultRolePermissions[Roles.SalesRep].ShouldContain(Permissions.Inventory.Read, "المندوب يرى رصيد سيارته");

        var rep = await factory.CreateClientForAsync("rep1");
        var van = await JsonAsync(rep, "/api/v1/inventory/my-van", ct);
        van.GetProperty("stock").GetArrayLength().ShouldBeGreaterThan(0, "سيارة المندوب فيها رصيد في بيانات العرض");
        var vanId = van.GetProperty("van").GetProperty("id").GetGuid();
        CostKeys(van).ShouldBeEmpty();
        CostKeys(await JsonAsync(rep, $"/api/v1/inventory/balances?locationId={vanId}", ct)).ShouldBeEmpty();

        // والمشرف يرى تكلفة السيارة نفسها: الحجب بالصلاحية لا بالموقع
        var supervisor = await factory.CreateClientForAsync("sup1");
        var seen = CostKeys(await JsonAsync(supervisor, $"/api/v1/inventory/balances?locationId={vanId}", ct));
        seen.ShouldContain("unitCost");
        seen.ShouldContain("value");
    }

    [Fact]
    public async Task Rep_SeesNoCostOrMarginInPricesQuotesInvoicesOrHisDay()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep1");

        var leaks = new List<string>();
        foreach (var path in (string[])["/api/v1/catalog/products", "/api/v1/sales/invoices", "/api/v1/sales/me/today", "/api/v1/field/me/closing"])
        {
            leaks.AddRange(CostKeys(await JsonAsync(rep, path, ct)).Select(k => $"{path}: {k}"));
        }

        var invoices = await JsonAsync(rep, "/api/v1/sales/invoices", ct);
        var invoiceId = invoices.GetProperty("items")[0].GetProperty("id").GetGuid();
        leaks.AddRange(CostKeys(await JsonAsync(rep, $"/api/v1/sales/invoices/{invoiceId}", ct)).Select(k => $"invoice: {k}"));

        var van = await JsonAsync(rep, "/api/v1/inventory/my-van", ct);
        var productId = van.GetProperty("stock")[0].GetProperty("productId").GetGuid();
        var customerId = (await JsonAsync(rep, "/api/v1/crm/customers?pageSize=1", ct)).GetProperty("items")[0].GetProperty("id").GetGuid();
        var quote = await rep.PostAsJsonAsync("/api/v1/sales/quote", new { customerId, paymentType = "Cash", lines = new[] { new { productId, quantity = 1 } } }, ct);
        quote.StatusCode.ShouldBe(HttpStatusCode.OK);
        leaks.AddRange(CostKeys(await quote.Content.ReadFromJsonAsync<JsonElement>(ct)).Select(k => $"quote: {k}"));

        Assert.True(leaks.Count == 0, "التكلفة أو الهامش يصلان إلى المندوب:\n" + string.Join("\n", leaks));
    }

    [Fact]
    public async Task WarehouseKeeper_SeesNoCostInStockOrStockDocuments()
    {
        var ct = TestContext.Current.CancellationToken;
        var keeper = await factory.CreateClientForAsync("store1");

        var leaks = new List<string>();
        foreach (var path in (string[])[
            "/api/v1/inventory/overview", "/api/v1/inventory/locations", "/api/v1/inventory/balances", "/api/v1/inventory/movements",
            "/api/v1/inventory/transfers", "/api/v1/inventory/requests", "/api/v1/inventory/counts", "/api/v1/catalog/products"])
        {
            leaks.AddRange(CostKeys(await JsonAsync(keeper, path, ct)).Select(k => $"{path}: {k}"));
        }

        Assert.True(leaks.Count == 0, "التكلفة أو قيمة المخزون تصلان إلى أمين المستودع:\n" + string.Join("\n", leaks));
    }

    [Fact]
    public void CostRead_IsGrantedToTheFourApprovedRolesOnly_AndToEveryProfitabilityReader()
    {
        var holders = Permissions.DefaultRolePermissions.Where(r => r.Value.Contains(Permissions.Catalog.CostRead)).Select(r => r.Key).Order().ToList();
        holders.ShouldBe([Roles.FieldSupervisor, Roles.FinanceManager, Roles.GeneralManager, Roles.SalesManager], ignoreOrder: true);

        // تقارير الربحية مبنية على التكلفة: من يقرؤها يملك التكلفة، وإلا رأى الهامش من باب آخر
        Permissions.DefaultRolePermissions.Where(r => r.Value.Contains(Permissions.Profitability.Read))
            .Select(r => r.Key).ShouldAllBe(role => holders.Contains(role));
    }

    private static async Task<JsonElement> JsonAsync(HttpClient client, string path, CancellationToken ct)
    {
        var response = await client.GetAsync(path, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, path);
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    /// <summary>كل مفتاح تكلفة أو هامش أو قيمة مخزون بالتكلفة، في أي عمق من الاستجابة.</summary>
    private static SortedSet<string> CostKeys(JsonElement json)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        Walk(json);
        return found;

        void Walk(JsonElement e)
        {
            switch (e.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var p in e.EnumerateObject())
                    {
                        if (CostKey().IsMatch(p.Name))
                        {
                            found.Add(p.Name);
                        }

                        Walk(p.Value);
                    }

                    break;
                case JsonValueKind.Array:
                    foreach (var item in e.EnumerateArray())
                    {
                        Walk(item);
                    }

                    break;
            }
        }
    }

    [GeneratedRegex("^(unitCost|standardCost|cost|costAmount|margin|marginPercent|belowCost|grossProfit|value|totalValue|warehouseValue|vanValue|inTransitValue|varianceValue|lowMargin.*)$")]
    private static partial Regex CostKey();
}
