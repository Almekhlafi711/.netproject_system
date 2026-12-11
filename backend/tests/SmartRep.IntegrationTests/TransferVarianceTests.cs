using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// F5.5 (UC-16، النشاط 3.6.8، الحالة 3.8.2، BR-09، D5.4، D5.7): فرق الاستلام بسبب إلزامي يُرفع لمحرك الاعتماد الموحد، فيعتمده
/// المشرف من مركز الاعتمادات فتُرحَّل حركة الفرق على موقع «فروق التحويل» باسم المسؤول (الخارج = المستلم + الفرق)، أو يرفضه
/// فيُعاد للعدّ. وما كان ضمن حد التسامح يُسوّى دون اعتماد.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class TransferVarianceTests(SmartRepApiFactory factory)
{
    private const string TolerancePolicy = "inventory.receipt.tolerance_percent";

    private sealed record Balance(Guid LocationId, Guid ProductId, decimal Quantity);

    private sealed record Location(Guid Id, string Kind, Guid? RepId);

    private sealed record MyVan(Location? Van, List<Balance> Stock);

    private sealed record Transfer(Guid Id, string Status, decimal Variance, string? VarianceReason, string? ResponsibleName, bool CanReceive);

    [Fact]
    public async Task ApprovedVariance_IsAMovementOnTheVarianceLocation_InTheResponsiblesName()
    {
        var ct = TestContext.Current.CancellationToken;
        var (rep, keeper, supervisor) = await ClientsAsync();
        var (transferId, productId, van) = await LoadAsync(rep, keeper, 8, ct);

        // بلا سبب يُرفض، ولا يدخل شيء
        var noReason = await ReceiveAsync(rep, transferId, productId, 6, reason: null, ct);
        noReason.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await noReason.Content.ReadAsStringAsync(ct)).ShouldContain("Inventory.VarianceReasonRequired");

        var received = await ReceiveAsync(rep, transferId, productId, 6, "DamagedOrLost", ct);
        received.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await received.Content.ReadFromJsonAsync<string>(ct)).ShouldBe("PendingVariance");

        // الاعتماد الخاص القديم أُزيل: القرار من مركز الاعتمادات وحده
        (await supervisor.PostAsync($"/api/v1/inventory/transfers/{transferId}/settle", null, ct)).StatusCode
            .ShouldBeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);

        var request = await ApprovalExecution.OpenedAsync(supervisor, transferId, ct);
        request.Type.ShouldBe("TransferVariance");
        (await rep.PostAsJsonAsync($"/api/v1/gov/approvals/{request.Id}/decide", new { decision = "Approve" }, ct)).StatusCode
            .ShouldNotBe(HttpStatusCode.OK, "المستلم لا يعتمد فرقه (BR-02)");
        (await supervisor.PostAsJsonAsync($"/api/v1/gov/approvals/{request.Id}/decide", new { decision = "Approve" }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ApprovalExecution.WaitAsync(supervisor, transferId, ct)).Execution.ShouldBe("Executed");

        var transfer = (await supervisor.GetFromJsonAsync<List<Transfer>>("/api/v1/inventory/transfers?status=Settled", ct))!.Single(t => t.Id == transferId);
        (transfer.Variance, transfer.VarianceReason).ShouldBe((2m, "DamagedOrLost"));
        transfer.ResponsibleName.ShouldNotBeNullOrWhiteSpace();

        // حركة الفرق: على موقع «فروق التحويل» لفرع التحويل، مربوطة به وبالمسؤول (المستلم لتلف أو فقد)
        var variance = await RowsAsync(
            $"""
             SELECT LOWER(CONCAT(m.Quantity, '|', m.Type, '|', l.Kind, '|', m.ResponsibleId))
             FROM inv.Movements m JOIN inv.Locations l ON l.Id = m.LocationId
             WHERE m.DocumentId = '{transferId}' AND m.Type = N'Variance'
             """, ct);
        variance.ShouldBe([$"2.0000|variance|variance|{van.RepId}"]);

        // لا كمية بلا مالك: الخارج = الداخل + الفرق
        (await RowsAsync($"SELECT CONCAT(SUM(Quantity), '') FROM inv.Movements WHERE DocumentId = '{transferId}'", ct)).ShouldBe(["0.0000"]);

        // موقع الفروق يُسوّى بحركات الفروق وحدها: لا يُحوَّل منه
        var varianceLocation = (await RowsAsync(
            $"SELECT CONVERT(nvarchar(36), m.LocationId) FROM inv.Movements m WHERE m.DocumentId = '{transferId}' AND m.Type = N'Variance'", ct)).Single();
        var warehouse = (await keeper.GetFromJsonAsync<List<Location>>("/api/v1/inventory/locations", ct))!.First(l => l.Kind == "Warehouse");
        var moved = await keeper.PostAsJsonAsync("/api/v1/inventory/transfers",
            new { fromLocationId = varianceLocation, toLocationId = warehouse.Id, lines = new[] { new { productId, quantity = 1m } } }, ct);
        moved.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await moved.Content.ReadAsStringAsync(ct)).ShouldContain("Inventory.VarianceLocationLocked");
    }

    [Fact]
    public async Task RejectedVariance_GoesBackForRecount_AndTheRecountClosesIt()
    {
        var ct = TestContext.Current.CancellationToken;
        var (rep, keeper, supervisor) = await ClientsAsync();
        var (transferId, productId, van) = await LoadAsync(rep, keeper, 5, ct);
        var before = await VanQtyAsync(rep, productId, ct);

        (await ReceiveAsync(rep, transferId, productId, 3, "ShortDispatched", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var request = await ApprovalExecution.OpenedAsync(supervisor, transferId, ct);
        (await supervisor.PostAsJsonAsync($"/api/v1/gov/approvals/{request.Id}/decide", new { decision = "Reject", note = "أعد العدّ" }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ApprovalExecution.WaitAsync(supervisor, transferId, ct)).Execution.ShouldBe("Executed");

        var mine = (await rep.GetFromJsonAsync<List<Transfer>>("/api/v1/inventory/transfers", ct))!.Single(t => t.Id == transferId);
        (mine.Status, mine.CanReceive).ShouldBe(("Recount", true));

        // وُجد الباقي: يدخل الفرق وحده، ويُغلق بلا فرق ولا حركة فرق
        (await ReceiveAsync(rep, transferId, productId, 5, reason: null, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await VanQtyAsync(rep, productId, ct)).ShouldBe(before + 5);
        (await RowsAsync($"SELECT CONCAT(COUNT(*), '') FROM inv.Movements WHERE DocumentId = '{transferId}' AND Type = N'Variance'", ct)).ShouldBe(["0"]);
        van.Id.ShouldNotBe(Guid.Empty);
    }

    [Fact]
    public async Task VarianceWithinTheTolerancePolicy_SettlesWithoutApproval()
    {
        var ct = TestContext.Current.CancellationToken;
        var (rep, keeper, _) = await ClientsAsync();
        var gm = await factory.CreateClientForAsync("gm");
        (await gm.PutAsJsonAsync($"/api/v1/gov/policies/{TolerancePolicy}", new { value = "50" }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        try
        {
            var (transferId, productId, _) = await LoadAsync(rep, keeper, 4, ct);
            var received = await ReceiveAsync(rep, transferId, productId, 3, "DamagedOrLost", ct);
            (await received.Content.ReadFromJsonAsync<string>(ct)).ShouldBe("Settled");
            (await RowsAsync($"SELECT CONCAT(SUM(Quantity), '') FROM inv.Movements WHERE DocumentId = '{transferId}' AND Type = N'Variance'", ct)).ShouldBe(["1.0000"]);
        }
        finally
        {
            (await gm.PutAsJsonAsync($"/api/v1/gov/policies/{TolerancePolicy}", new { value = "0" }, CancellationToken.None)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }
    }

    private async Task<(HttpClient Rep, HttpClient Keeper, HttpClient Supervisor)> ClientsAsync() =>
        (await factory.CreateClientForAsync("rep3"), await factory.CreateClientForAsync("store1"), await factory.CreateClientForAsync("sup2"));

    /// <summary>المندوب يطلب وأمين المستودع يحمّل الكمية كاملة: تحويل «في الطريق» لصنف واحد.</summary>
    private static async Task<(Guid TransferId, Guid ProductId, Location Van)> LoadAsync(HttpClient rep, HttpClient keeper, decimal quantity, CancellationToken ct)
    {
        var locations = (await keeper.GetFromJsonAsync<List<Location>>("/api/v1/inventory/locations", ct))!;
        var warehouse = locations.First(l => l.Kind == "Warehouse");
        var stock = (await keeper.GetFromJsonAsync<List<Balance>>($"/api/v1/inventory/balances?locationId={warehouse.Id}", ct))!;
        var productId = stock.First(b => b.Quantity > 50).ProductId;

        var requested = await rep.PostAsJsonAsync("/api/v1/inventory/requests", new { lines = new[] { new { productId, quantity } } }, ct);
        requested.StatusCode.ShouldBe(HttpStatusCode.Created);
        var requestId = await requested.Content.ReadFromJsonAsync<Guid>(ct);
        var loaded = await keeper.PostAsJsonAsync($"/api/v1/inventory/requests/{requestId}/load", new { lines = (object?)null }, ct);
        loaded.StatusCode.ShouldBe(HttpStatusCode.OK);
        var van = (await rep.GetFromJsonAsync<MyVan>("/api/v1/inventory/my-van", ct))!.Van!;
        return (await loaded.Content.ReadFromJsonAsync<Guid>(ct), productId, van);
    }

    private static Task<HttpResponseMessage> ReceiveAsync(HttpClient rep, Guid transferId, Guid productId, decimal quantity, string? reason, CancellationToken ct) =>
        rep.PostAsJsonAsync($"/api/v1/inventory/transfers/{transferId}/receive",
            new { lines = new[] { new { productId, quantity } }, varianceReason = reason, note = "عدّ المندوب" }, ct);

    private static async Task<decimal> VanQtyAsync(HttpClient rep, Guid productId, CancellationToken ct) =>
        (await rep.GetFromJsonAsync<MyVan>("/api/v1/inventory/my-van", ct))!.Stock.SingleOrDefault(b => b.ProductId == productId)?.Quantity ?? 0;

    private static async Task<List<string>> RowsAsync(string sql, CancellationToken ct)
    {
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
