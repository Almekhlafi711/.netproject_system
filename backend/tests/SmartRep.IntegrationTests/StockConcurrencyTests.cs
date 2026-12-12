using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// تزامن رصيد المخزون على SQL Server الفعلي (F5.4): طلبان مستقلان (اتصال وسياق ومعاملة لكل منهما) يكتبان سطر الرصيد نفسه
/// في وقت واحد، بتداخل مضبوط لا بالمصادفة: الاختبار يمسك قفل تحديث على سطر الرصيد (أو على مكانه إن لم يوجد)، فيقرأ
/// الطلبان النسخة نفسها ويتوقفان عند الكتابة، ولا يُفلت القفل حتى يثبت أن الاثنين ينتظران. ثم يُفحص الناتج النهائي في
/// القاعدة: الرصيد = مجموع الحركات، والمستندات والحركات بالعدد المتوقع، ولا يُرد على أي منهما بـ 409.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class StockConcurrencyTests(SmartRepApiFactory factory)
{
    private sealed record Location(Guid Id, string Kind, Guid? RepId);

    private sealed record Balance(Guid LocationId, Guid ProductId, decimal Quantity);

    private sealed record Customer(Guid Id, double? Latitude, double? Longitude);

    private sealed record Day(List<Customer> Customers);

    private sealed record Item(Guid ProductId, decimal VanQuantity);

    private sealed record Catalog(List<Item> Items);

    private sealed record ClosingPreview(decimal ExpectedCash);

    private sealed record PartnerItem(Guid ProductId, decimal Available);

    private sealed record PartnerCatalog(List<PartnerItem> Items);

    private sealed record PartnerProfit(bool Loss);

    private sealed record PartnerPreview(PartnerProfit Profit, bool NeedsApproval);

    private sealed record PartnerOrder(Guid Id);

    private sealed record Territory(Guid Id, bool IsActive);

    private sealed record Territories(List<Territory> Items);

    [Fact]
    public async Task TwoLoads_OfTheSameWarehouseItem_BothSucceed_AndTheBalanceMatchesItsMovements()
    {
        var ct = TestContext.Current.CancellationToken;
        var keeper = await factory.CreateClientForAsync("store1");
        var rep3 = await factory.CreateClientForAsync("rep3");
        var rep4 = await factory.CreateClientForAsync("rep4");
        var warehouse = await WarehouseAsync(keeper, ct);
        var item = (await keeper.GetFromJsonAsync<List<Balance>>($"/api/v1/inventory/balances?locationId={warehouse}", ct))!
            .First(b => b.Quantity > 20);

        var first = await RequestAsync(rep3, item.ProductId, 3, ct);
        var second = await RequestAsync(rep4, item.ProductId, 3, ct);
        var before = await QuantityAsync(warehouse, item.ProductId, ct);

        var (a, b) = await OverlapAsync(
            warehouse, item.ProductId,
            () => keeper.PostAsJsonAsync($"/api/v1/inventory/requests/{first}/load", new { lines = (object?)null }, ct),
            () => keeper.PostAsJsonAsync($"/api/v1/inventory/requests/{second}/load", new { lines = (object?)null }, ct),
            ct);

        a.StatusCode.ShouldBe(HttpStatusCode.OK, await a.Content.ReadAsStringAsync(ct));
        b.StatusCode.ShouldBe(HttpStatusCode.OK, await b.Content.ReadAsStringAsync(ct));
        (await QuantityAsync(warehouse, item.ProductId, ct)).ShouldBe(before - 6);
        await ShouldMatchMovementsAsync(warehouse, item.ProductId, ct);
        (await ScalarAsync<int>(
            "SELECT COUNT(*) FROM inv.Transfers WHERE RequestId IN (@a, @b)", ct, ("a", first), ("b", second))).ShouldBe(2);
    }

    [Fact]
    public async Task TwoReceipts_IntoTheSameVanItem_BothSucceed_AndTheBalanceMatchesItsMovements()
    {
        var ct = TestContext.Current.CancellationToken;
        var keeper = await factory.CreateClientForAsync("store1");
        var rep = await factory.CreateClientForAsync("rep3");
        var van = await VanAsync(keeper, "rep3", ct);
        var warehouse = await WarehouseAsync(keeper, ct);
        var item = await ScalarAsync<Guid>(
            """
            SELECT TOP 1 w.ProductId FROM inv.Balances w JOIN inv.Balances v ON v.ProductId = w.ProductId AND v.LocationId = @van
            WHERE w.LocationId = @warehouse AND w.Quantity > 20 ORDER BY w.ProductId
            """, ct, ("van", van), ("warehouse", warehouse));

        var first = await LoadAsync(rep, keeper, item, 2, ct);
        var second = await LoadAsync(rep, keeper, item, 2, ct);
        var before = await QuantityAsync(van, item, ct);

        var (a, b) = await OverlapAsync(
            van, item,
            () => rep.PostAsJsonAsync($"/api/v1/inventory/transfers/{first}/receive", new { lines = (object?)null, note = (string?)null }, ct),
            () => rep.PostAsJsonAsync($"/api/v1/inventory/transfers/{second}/receive", new { lines = (object?)null, note = (string?)null }, ct),
            ct);

        a.StatusCode.ShouldBe(HttpStatusCode.OK, await a.Content.ReadAsStringAsync(ct));
        b.StatusCode.ShouldBe(HttpStatusCode.OK, await b.Content.ReadAsStringAsync(ct));
        (await QuantityAsync(van, item, ct)).ShouldBe(before + 4);
        await ShouldMatchMovementsAsync(van, item, ct);
    }

    [Fact]
    public async Task TwoFirstReceipts_OfAnItemNotYetInTheVan_CreateOneBalanceRow_AndBothSucceed()
    {
        var ct = TestContext.Current.CancellationToken;
        var keeper = await factory.CreateClientForAsync("store1");
        var rep = await factory.CreateClientForAsync("rep3");
        var van = await VanAsync(keeper, "rep3", ct);
        var warehouse = await WarehouseAsync(keeper, ct);
        var item = await ScalarAsync<Guid?>(
            """
            SELECT TOP 1 w.ProductId FROM inv.Balances w
            WHERE w.LocationId = @warehouse AND w.Quantity > 20
              AND NOT EXISTS (SELECT 1 FROM inv.Balances v WHERE v.LocationId = @van AND v.ProductId = w.ProductId)
            ORDER BY w.ProductId
            """, ct, ("van", van), ("warehouse", warehouse));
        Assert.SkipWhen(item is null, "كل أصناف المستودع لها سطر في سيارة المندوب");

        var first = await LoadAsync(rep, keeper, item.Value, 2, ct);
        var second = await LoadAsync(rep, keeper, item.Value, 2, ct);

        var (a, b) = await OverlapAsync(
            van, item.Value,
            () => rep.PostAsJsonAsync($"/api/v1/inventory/transfers/{first}/receive", new { lines = (object?)null, note = (string?)null }, ct),
            () => rep.PostAsJsonAsync($"/api/v1/inventory/transfers/{second}/receive", new { lines = (object?)null, note = (string?)null }, ct),
            ct);

        a.StatusCode.ShouldBe(HttpStatusCode.OK, await a.Content.ReadAsStringAsync(ct));
        b.StatusCode.ShouldBe(HttpStatusCode.OK, await b.Content.ReadAsStringAsync(ct));
        (await ScalarAsync<int>("SELECT COUNT(*) FROM inv.Balances WHERE LocationId = @van AND ProductId = @p", ct, ("van", van), ("p", item.Value)))
            .ShouldBe(1);
        (await QuantityAsync(van, item.Value, ct)).ShouldBe(4);
        await ShouldMatchMovementsAsync(van, item.Value, ct);
    }

    [Fact]
    public async Task TwoSales_OfTheVansLastUnits_SellOnce_AndRejectTheOtherForStockNotConflict()
    {
        var ct = TestContext.Current.CancellationToken;
        var keeper = await factory.CreateClientForAsync("store1");
        var rep = await factory.CreateClientForAsync("rep3");
        var van = await VanAsync(keeper, "rep3", ct);

        await InVisitAsync(rep, async (customer, visitId) =>
        {
            var catalog = await rep.GetFromJsonAsync<Catalog>($"/api/v1/sales/sell-catalog/{customer}", ct);
            var item = catalog!.Items.First(i => i.VanQuantity is > 0 and <= 30);
            var invoicesBefore = await ScalarAsync<int>("SELECT COUNT(*) FROM sales.Invoices WHERE VisitId = @v", ct, ("v", visitId));

            var (a, b) = await OverlapAsync(
                van, item.ProductId,
                () => PostKeyed(rep, "/api/v1/sales/invoices", Sale(customer, item.ProductId, item.VanQuantity), ct),
                () => PostKeyed(rep, "/api/v1/sales/invoices", Sale(customer, item.ProductId, item.VanQuantity), ct),
                ct);

            var codes = new[] { a.StatusCode, b.StatusCode };
            var bodies = $"{a.StatusCode} / {b.StatusCode}: {await a.Content.ReadAsStringAsync(ct)} {await b.Content.ReadAsStringAsync(ct)}";
            codes.ShouldContain(HttpStatusCode.Created, bodies);
            codes.ShouldContain(HttpStatusCode.UnprocessableEntity, bodies);
            (await QuantityAsync(van, item.ProductId, ct)).ShouldBe(0);
            await ShouldMatchMovementsAsync(van, item.ProductId, ct);
            (await ScalarAsync<int>("SELECT COUNT(*) FROM sales.Invoices WHERE VisitId = @v", ct, ("v", visitId))).ShouldBe(invoicesBefore + 1);
        }, ct);
    }

    [Fact]
    public async Task ASale_AndAReceipt_OnTheSameVanItem_BothSucceed()
    {
        var ct = TestContext.Current.CancellationToken;
        var keeper = await factory.CreateClientForAsync("store1");
        var rep = await factory.CreateClientForAsync("rep3");
        var van = await VanAsync(keeper, "rep3", ct);

        await InVisitAsync(rep, async (customer, visitId) =>
        {
            var catalog = await rep.GetFromJsonAsync<Catalog>($"/api/v1/sales/sell-catalog/{customer}", ct);
            var item = catalog!.Items.First(i => i.VanQuantity >= 2);
            var transfer = await LoadAsync(rep, keeper, item.ProductId, 2, ct);
            var before = await QuantityAsync(van, item.ProductId, ct);

            var (a, b) = await OverlapAsync(
                van, item.ProductId,
                () => PostKeyed(rep, "/api/v1/sales/invoices", Sale(customer, item.ProductId, 1), ct),
                () => rep.PostAsJsonAsync($"/api/v1/inventory/transfers/{transfer}/receive", new { lines = (object?)null, note = (string?)null }, ct),
                ct);

            a.StatusCode.ShouldBe(HttpStatusCode.Created, await a.Content.ReadAsStringAsync(ct));
            b.StatusCode.ShouldBe(HttpStatusCode.OK, await b.Content.ReadAsStringAsync(ct));
            (await QuantityAsync(van, item.ProductId, ct)).ShouldBe(before - 1 + 2);
            await ShouldMatchMovementsAsync(van, item.ProductId, ct);
        }, ct);
    }

    /// <summary>
    /// طلبية الموزع (قناة التوزيع) والتحميل لسيارة المندوب يصرفان من سطر رصيد المستودع نفسه، وكل منهما في معاملة وحدة عمل
    /// مختلفة وبسلسلة ترقيم مختلفة (PO وLOD)، فلا يفصل بينهما قفل الرقم: هذا هو التصادم الحقيقي على رصيد المستودع.
    /// </summary>
    [Fact]
    public async Task APartnerOrder_AndALoad_OfTheSameWarehouseItem_BothSucceed()
    {
        var ct = TestContext.Current.CancellationToken;
        var keeper = await factory.CreateClientForAsync("store1");
        var manager = await factory.CreateClientForAsync("salesmgr");
        var rep = await factory.CreateClientForAsync("rep3");
        var warehouse = await WarehouseAsync(keeper, ct);
        var partnerId = await CreatePartnerAsync(manager, ct);

        var item = await PostableItemAsync(manager, partnerId, ct);
        var request = await RequestAsync(rep, item, 3, ct);
        var before = await QuantityAsync(warehouse, item, ct);

        var (a, b) = await OverlapAsync(
            warehouse, item,
            () => PostKeyed(manager, "/api/v1/distribution/orders", new { partnerId, lines = new[] { new { productId = item, quantity = 2 } } }, ct),
            () => keeper.PostAsJsonAsync($"/api/v1/inventory/requests/{request}/load", new { lines = (object?)null }, ct),
            ct);

        a.StatusCode.ShouldBe(HttpStatusCode.Created, await a.Content.ReadAsStringAsync(ct));
        b.StatusCode.ShouldBe(HttpStatusCode.OK, await b.Content.ReadAsStringAsync(ct));
        (await QuantityAsync(warehouse, item, ct)).ShouldBe(before - 5);
        await ShouldMatchMovementsAsync(warehouse, item, ct);
        (await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dist.Orders WHERE PartnerId = @p AND Status = 'Posted'", ct, ("p", partnerId))).ShouldBe(1);
    }

    /// <summary>
    /// طلبية موزع ومرتجع موزع على صنف المستودع نفسه: كلاهما في وحدة عمل التوزيع، وبسلسلتين مختلفتين (PO وPRT). قبل أن تمر
    /// وحدة عمل التوزيع بإعادة المحاولة كان الخاسر منهما يُرد بـ 409 أياً كان، فهذا الاختبار لا يعتمد على من يصل أولاً.
    /// </summary>
    [Fact]
    public async Task APartnerOrder_AndAPartnerReturn_OfTheSameWarehouseItem_BothSucceed()
    {
        var ct = TestContext.Current.CancellationToken;
        var keeper = await factory.CreateClientForAsync("store1");
        var manager = await factory.CreateClientForAsync("salesmgr");
        var warehouse = await WarehouseAsync(keeper, ct);
        var partnerId = await CreatePartnerAsync(manager, ct);
        var item = await PostableItemAsync(manager, partnerId, ct);

        var first = await PostKeyed(manager, "/api/v1/distribution/orders", new { partnerId, lines = new[] { new { productId = item, quantity = 2 } } }, ct);
        first.StatusCode.ShouldBe(HttpStatusCode.Created, await first.Content.ReadAsStringAsync(ct));
        var earlier = (await first.Content.ReadFromJsonAsync<PartnerOrder>(ct))!.Id;
        var before = await QuantityAsync(warehouse, item, ct);

        var (a, b) = await OverlapAsync(
            warehouse, item,
            () => PostKeyed(manager, "/api/v1/distribution/orders", new { partnerId, lines = new[] { new { productId = item, quantity = 3 } } }, ct),
            () => PostKeyed(manager, "/api/v1/distribution/returns",
                new { orderId = earlier, lines = new[] { new { productId = item, quantity = 1, sound = true } }, reason = "اختبار تزامن" }, ct),
            ct);

        a.StatusCode.ShouldBe(HttpStatusCode.Created, await a.Content.ReadAsStringAsync(ct));
        b.IsSuccessStatusCode.ShouldBeTrue(await b.Content.ReadAsStringAsync(ct));
        (await QuantityAsync(warehouse, item, ct)).ShouldBe(before - 3 + 1);
        await ShouldMatchMovementsAsync(warehouse, item, ct);
        (await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dist.Orders WHERE PartnerId = @p AND Status = 'Posted'", ct, ("p", partnerId))).ShouldBe(2);
        (await ScalarAsync<int>("SELECT COUNT(*) FROM dist.Returns WHERE OrderId = @o", ct, ("o", earlier))).ShouldBe(1);
    }

    private static object Sale(Guid customerId, Guid productId, decimal quantity) =>
        new { documentId = Guid.NewGuid(), customerId, paymentType = "Cash", lines = new[] { new { productId, quantity, discountPercent = 0 } } };

    /// <summary>رحلة وزيارة مفتوحة لعميل في خطة اليوم، ثم إغلاق الرحلة بالنقد المتوقع، فلا تبقى رحلة مفتوحة لاختبار آخر.</summary>
    private static async Task InVisitAsync(HttpClient rep, Func<Guid, Guid, Task> work, CancellationToken ct)
    {
        var day = await rep.GetFromJsonAsync<Day>("/api/v1/field/me/day", ct);
        var customer = day!.Customers.First(c => c.Latitude.HasValue);
        var at = new { latitude = customer.Latitude!.Value, longitude = customer.Longitude!.Value, accuracyMeters = 8.0, isMocked = false };
        (await rep.PostAsJsonAsync("/api/v1/field/me/trip/start", new { position = at }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var visit = await rep.PostAsJsonAsync("/api/v1/field/me/visits", new { customerId = customer.Id, position = at }, ct);
        visit.StatusCode.ShouldBe(HttpStatusCode.OK);
        var visitId = await visit.Content.ReadFromJsonAsync<Guid>(ct);
        try
        {
            await work(customer.Id, visitId);
        }
        finally
        {
            await rep.PostAsJsonAsync($"/api/v1/field/me/visits/{visitId}/checkout", new { outcome = "Sale" }, ct);
            var preview = await rep.GetFromJsonAsync<ClosingPreview>("/api/v1/field/me/closing", ct);
            (await rep.PostAsJsonAsync("/api/v1/field/me/closing", new { actualCash = preview!.ExpectedCash }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    /// <summary>
    /// التداخل المضبوط: قفل تحديث (UPDLOCK) مع HOLDLOCK على سطر الرصيد أو على مكانه في الفهرس الفريد. القراءة بنسخة
    /// READ_COMMITTED_SNAPSHOT لا تنتظره، فيقرأ الطلبان النسخة نفسها، ثم تنتظر كتابتهما. يُفلت القفل فقط بعد أن تُظهر
    /// sys.dm_exec_requests أن الطلبين معاً عالقان في سلسلة تبدأ من جلسة الاختبار.
    /// </summary>
    private static async Task<(HttpResponseMessage A, HttpResponseMessage B)> OverlapAsync(
        Guid locationId, Guid productId, Func<Task<HttpResponseMessage>> first, Func<Task<HttpResponseMessage>> second, CancellationToken ct)
    {
        await using var gate = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await gate.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await gate.BeginTransactionAsync(ct);
        await using (var hold = new SqlCommand(
            "SELECT Quantity FROM inv.Balances WITH (UPDLOCK, HOLDLOCK, ROWLOCK) WHERE LocationId = @l AND ProductId = @p", gate, transaction))
        {
            hold.Parameters.AddWithValue("l", locationId);
            hold.Parameters.AddWithValue("p", productId);
            await hold.ExecuteScalarAsync(ct);
        }

        int spid;
        await using (var me = new SqlCommand("SELECT @@SPID", gate, transaction))
        {
            spid = Convert.ToInt32(await me.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture);
        }

        var a = Task.Run(first, ct);
        var b = Task.Run(second, ct);

        var waiting = 0;
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (waiting < 2 && DateTime.UtcNow < deadline && !a.IsCompleted && !b.IsCompleted)
        {
            waiting = await ScalarAsync<int>(
                """
                WITH chain AS (
                    SELECT session_id FROM sys.dm_exec_requests WHERE blocking_session_id = @spid
                    UNION ALL
                    SELECT r.session_id FROM sys.dm_exec_requests r JOIN chain c ON r.blocking_session_id = c.session_id)
                SELECT COUNT(*) FROM chain
                """, ct, ("spid", spid));
            if (waiting < 2)
            {
                await Task.Delay(25, ct);
            }
        }

        var overlapped = waiting >= 2;
        await transaction.RollbackAsync(ct);
        var results = (await a, await b);
        overlapped.ShouldBeTrue("لم يتداخل الطلبان: أحدهما انتهى قبل أن ينتظر الآخر عند سطر الرصيد");
        return results;
    }

    private static async Task<Guid> CreatePartnerAsync(HttpClient manager, CancellationToken ct)
    {
        var territories = (await manager.GetFromJsonAsync<Territories>("/api/v1/org/territories", ct))!.Items;
        var response = await manager.PostAsJsonAsync("/api/v1/crm/partners", new
        {
            branchId = (Guid?)null,
            partner = new
            {
                name = $"موزع تزامن {Guid.NewGuid():N}"[..20], kind = "Distributor", territoryId = territories.First(t => t.IsActive).Id,
                contactPerson = "اختبار", phone = "770000000", city = "صنعاء", address = (string?)null,
                tradeDiscountPercent = 0, paymentTermDays = 0, creditLimit = 100_000_000,
                contractStart = DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(-1), contractEnd = (DateOnly?)null, notes = (string?)null,
                tiers = new[] { new { minQuantity = 1_000_000, bonusPercent = 1 } },
            },
        }, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(ct));
        return await response.Content.ReadFromJsonAsync<Guid>(ct);
    }

    /// <summary>صنف تُرحَّل طلبيته مباشرة (رابحة ولا تحتاج اعتماداً)، فيصل طلبها إلى سطر رصيد المستودع.</summary>
    private static async Task<Guid> PostableItemAsync(HttpClient manager, Guid partnerId, CancellationToken ct)
    {
        var catalog = (await manager.GetFromJsonAsync<PartnerCatalog>($"/api/v1/distribution/catalog/{partnerId}", ct))!;
        foreach (var candidate in catalog.Items.Where(i => i.Available > 20))
        {
            var preview = await (await manager.PostAsJsonAsync("/api/v1/distribution/orders/preview",
                new { partnerId, lines = new[] { new { productId = candidate.ProductId, quantity = 3 } } }, ct)).Content.ReadFromJsonAsync<PartnerPreview>(ct);
            if (preview is { Profit.Loss: false, NeedsApproval: false })
            {
                return candidate.ProductId;
            }
        }

        throw new InvalidOperationException("يلزم صنف تُرحَّل طلبيته دون اعتماد");
    }

    private static async Task<Guid> RequestAsync(HttpClient rep, Guid productId, decimal quantity, CancellationToken ct)
    {
        var requested = await rep.PostAsJsonAsync("/api/v1/inventory/requests", new { lines = new[] { new { productId, quantity } } }, ct);
        requested.StatusCode.ShouldBe(HttpStatusCode.Created, await requested.Content.ReadAsStringAsync(ct));
        return await requested.Content.ReadFromJsonAsync<Guid>(ct);
    }

    private static async Task<Guid> LoadAsync(HttpClient rep, HttpClient keeper, Guid productId, decimal quantity, CancellationToken ct)
    {
        var request = await RequestAsync(rep, productId, quantity, ct);
        var loaded = await keeper.PostAsJsonAsync($"/api/v1/inventory/requests/{request}/load", new { lines = (object?)null }, ct);
        loaded.StatusCode.ShouldBe(HttpStatusCode.OK, await loaded.Content.ReadAsStringAsync(ct));
        return await loaded.Content.ReadFromJsonAsync<Guid>(ct);
    }

    private static async Task<Guid> WarehouseAsync(HttpClient keeper, CancellationToken ct) =>
        (await keeper.GetFromJsonAsync<List<Location>>("/api/v1/inventory/locations", ct))!.First(l => l.Kind == "Warehouse").Id;

    private static Task<Guid> VanAsync(HttpClient keeper, string userName, CancellationToken ct) =>
        ScalarAsync<Guid>(
            "SELECT l.Id FROM inv.Locations l JOIN [identity].Users u ON u.Id = l.RepId WHERE l.Kind = 'Van' AND u.UserName = @u", ct, ("u", userName));

    private static Task<decimal> QuantityAsync(Guid locationId, Guid productId, CancellationToken ct) =>
        ScalarAsync<decimal>(
            "SELECT ISNULL(SUM(Quantity), 0) FROM inv.Balances WHERE LocationId = @l AND ProductId = @p", ct, ("l", locationId), ("p", productId));

    private static async Task ShouldMatchMovementsAsync(Guid locationId, Guid productId, CancellationToken ct)
    {
        var movements = await ScalarAsync<decimal>(
            "SELECT ISNULL(SUM(Quantity), 0) FROM inv.Movements WHERE LocationId = @l AND ProductId = @p", ct, ("l", locationId), ("p", productId));
        (await QuantityAsync(locationId, productId, ct)).ShouldBe(movements);
    }

    private static async Task<HttpResponseMessage> PostKeyed(HttpClient client, string url, object body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await client.SendAsync(request, ct);
    }

    private static async Task<T> ScalarAsync<T>(string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var result = await command.ExecuteScalarAsync(ct);
        return result is null or DBNull ? default! : (T)result;
    }
}
