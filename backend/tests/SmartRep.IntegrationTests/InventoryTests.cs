using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// المخزون المتحرك (الدورة S4): الطلب ← التحميل («في الطريق») ← الاستلام بنقص ← اعتماد الفرق،
/// ثم جرد أعمى ← اعتماد من شخص آخر ← حركة تسوية مستقلة (BR-09، BR-02).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class InventoryTests(SmartRepApiFactory factory)
{
    private sealed record Balance(Guid LocationId, Guid ProductId, string ProductName, decimal Quantity);

    private sealed record Location(Guid Id, string Kind, Guid? RepId);

    private sealed record Line(Guid ProductId, decimal Quantity, decimal? Received, decimal? SystemQuantity, decimal? Difference);

    private sealed record Transfer(Guid Id, string Status, decimal Variance, bool CanReceive, bool CanSettle, List<Line> Lines);

    private sealed record Count(Guid Id, string Status, bool CanReview, List<Line> Lines);

    private sealed record MyVan(Location? Van, List<Balance> Stock);

    private sealed record Movement(string Type, decimal Quantity, decimal BalanceAfter, string DocumentNumber);

    private sealed record Page<T>(List<T> Items);

    [Fact]
    public async Task Request_Load_Receive_WithVariance_ThenBlindCount()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep3");
        var keeper = await factory.CreateClientForAsync("store1");
        var supervisor = await factory.CreateClientForAsync("sup2");

        var warehouseStock = await keeper.GetFromJsonAsync<List<Balance>>("/api/v1/inventory/balances", ct);
        var locations = await keeper.GetFromJsonAsync<List<Location>>("/api/v1/inventory/locations", ct);
        var warehouse = locations!.First(l => l.Kind == "Warehouse");
        var item = warehouseStock!.First(b => b.LocationId == warehouse.Id && b.Quantity > 50);

        // 1) المندوب يطلب 10
        var requested = await rep.PostAsJsonAsync("/api/v1/inventory/requests", new { lines = new[] { new { productId = item.ProductId, quantity = 10 } } }, ct);
        requested.StatusCode.ShouldBe(HttpStatusCode.Created);
        var requestId = await requested.Content.ReadFromJsonAsync<Guid>(ct);

        // المندوب لا يحمّل لنفسه
        (await rep.PostAsJsonAsync($"/api/v1/inventory/requests/{requestId}/load", new { lines = (object?)null }, ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // 2) أمين المستودع يحمّل 8: تخرج من المستودع فوراً
        var loaded = await keeper.PostAsJsonAsync($"/api/v1/inventory/requests/{requestId}/load", new { lines = new[] { new { productId = item.ProductId, quantity = 8 } } }, ct);
        loaded.StatusCode.ShouldBe(HttpStatusCode.OK);
        var transferId = await loaded.Content.ReadFromJsonAsync<Guid>(ct);
        var afterLoad = await keeper.GetFromJsonAsync<List<Balance>>($"/api/v1/inventory/balances?locationId={warehouse.Id}", ct);
        afterLoad!.Single(b => b.ProductId == item.ProductId).Quantity.ShouldBe(item.Quantity - 8);

        // 3) المندوب يستلم 7 فقط: يدخل سيارته 7، والفرق ينتظر الاعتماد
        var vanBefore = (await rep.GetFromJsonAsync<MyVan>("/api/v1/inventory/my-van", ct))!.Stock.SingleOrDefault(b => b.ProductId == item.ProductId)?.Quantity ?? 0;
        var received = await rep.PostAsJsonAsync($"/api/v1/inventory/transfers/{transferId}/receive",
            new { lines = new[] { new { productId = item.ProductId, quantity = 7 } }, note = "كرتون تالف" }, ct);
        received.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await received.Content.ReadFromJsonAsync<string>(ct)).ShouldBe("PendingVariance");
        var van = await rep.GetFromJsonAsync<MyVan>("/api/v1/inventory/my-van", ct);
        van!.Stock.Single(b => b.ProductId == item.ProductId).Quantity.ShouldBe(vanBefore + 7);

        // 4) المشرف يعتمد الفرق (BR-02: ليس المستلم)
        var transfers = await supervisor.GetFromJsonAsync<List<Transfer>>("/api/v1/inventory/transfers?status=PendingVariance", ct);
        transfers!.Single(t => t.Id == transferId).CanSettle.ShouldBeTrue();
        (await supervisor.PostAsync($"/api/v1/inventory/transfers/{transferId}/settle", null, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // 5) جرد أعمى: المندوب يعدّ أقل بـ 2، ولا يرى رصيد النظام
        var counted = vanBefore + 7 - 2;
        var count = await rep.PostAsJsonAsync("/api/v1/inventory/counts", new { lines = new[] { new { productId = item.ProductId, quantity = counted } } }, ct);
        count.StatusCode.ShouldBe(HttpStatusCode.Created);
        var countId = await count.Content.ReadFromJsonAsync<Guid>(ct);
        var mine = await rep.GetFromJsonAsync<List<Count>>("/api/v1/inventory/counts", ct);
        mine!.Single(c => c.Id == countId).Lines.ShouldAllBe(l => l.SystemQuantity == null);

        // المندوب لا يعتمد جرد سيارته (BR-02)، والمشرف يعتمد فتُرحَّل حركة تسوية -2
        (await rep.PostAsJsonAsync($"/api/v1/inventory/counts/{countId}/review", new { approve = true }, ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var review = await supervisor.GetFromJsonAsync<List<Count>>("/api/v1/inventory/counts?status=Submitted", ct);
        review!.Single(c => c.Id == countId).Lines.Single(l => l.ProductId == item.ProductId).Difference.ShouldBe(-2);
        (await supervisor.PostAsJsonAsync($"/api/v1/inventory/counts/{countId}/review", new { approve = true }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var finalVan = await rep.GetFromJsonAsync<MyVan>("/api/v1/inventory/my-van", ct);
        finalVan!.Stock.Single(b => b.ProductId == item.ProductId).Quantity.ShouldBe(counted);
        var movements = await rep.GetFromJsonAsync<Page<Movement>>($"/api/v1/inventory/movements?productId={item.ProductId}&type=Adjustment", ct);
        movements!.Items.ShouldContain(m => m.Quantity == -2 && m.BalanceAfter == counted && m.DocumentNumber.StartsWith("CNT-"));

        // لا يمكن إخراج أكثر من الرصيد
        var tooMuch = await keeper.PostAsJsonAsync("/api/v1/inventory/transfers",
            new { fromLocationId = warehouse.Id, toLocationId = finalVan.Van!.Id, lines = new[] { new { productId = item.ProductId, quantity = 999_999 } } }, ct);
        tooMuch.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        (await BalancesThatDisagreeWithTheirMovementsAsync(ct)).ShouldBeEmpty();
    }

    /// <summary>
    /// F5.1 (BR-09، الهدف 1.3 رقم 4): الرصيد ناتج الحركات وحدها. لكل موقع وصنف في القاعدة كلها (بيانات العرض وما أحدثته كل
    /// الاختبارات قبله): الرصيد = مجموع الحركات، ويساوي «الرصيد بعد» في آخر حركة أثرت فيه.
    /// </summary>
    [Fact]
    public async Task EveryBalance_EqualsTheSumOfItsMovements()
    {
        var ct = TestContext.Current.CancellationToken;
        _ = factory.Server;

        (await BalancesThatDisagreeWithTheirMovementsAsync(ct)).ShouldBeEmpty();
    }

    private static async Task<List<string>> BalancesThatDisagreeWithTheirMovementsAsync(CancellationToken ct)
    {
        const string sql = """
            WITH sums AS (
                SELECT LocationId, ProductId, SUM(Quantity) AS Total FROM inv.Movements GROUP BY LocationId, ProductId)
            SELECT CONCAT(COALESCE(b.LocationId, s.LocationId), '/', COALESCE(b.ProductId, s.ProductId),
                          ': balance ', COALESCE(b.Quantity, 0), ', movements ', COALESCE(s.Total, 0), ', last after ', last.BalanceAfter)
            FROM inv.Balances b
            FULL JOIN sums s ON s.LocationId = b.LocationId AND s.ProductId = b.ProductId
            LEFT JOIN inv.Movements last ON last.Id = b.LastMovementId
            WHERE COALESCE(b.Quantity, 0) <> COALESCE(s.Total, 0)
               OR (b.LastMovementId IS NOT NULL AND last.BalanceAfter <> b.Quantity)
            """;
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<string>();
        while (await reader.ReadAsync(ct))
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }
}
