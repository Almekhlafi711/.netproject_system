using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// F2.2 (S4، الحالة 3.8.3، NFR-07): القرار يُحفظ مع حدثه في معاملة واحدة، ثم تطبق الوحدة صاحبة المستند أثره في الخلفية
/// عبر الـ Outbox وتبلّغ المحرك بالنتيجة: «منفّذ»، أو «تعذّر التنفيذ» بسببه والقرار محفوظ. وإعادة الحدث لا تكرر الأثر.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ApprovalExecutionTests(SmartRepApiFactory factory)
{
    private sealed record Customer(Guid Id, string Name, double? Latitude, double? Longitude);

    private sealed record Day(List<Customer> Customers);

    private sealed record Item(Guid ProductId, string Name, decimal Price, decimal MinPrice, decimal VanQuantity);

    private sealed record Catalog(List<Item> Items, decimal RepMaxDiscount);

    private sealed record Created(Guid Id, string? Number, string Status);

    private sealed record Invoice(Guid Id, string? Number, string Status);

    private sealed record Decision(Guid RequestId, string Status, bool Final, string Execution);

    private sealed record Balance(Guid ProductId, decimal Quantity);

    private sealed record MyVan(List<Balance> Stock);

    private sealed record Alert(string Kind, string Title);

    private sealed record Feed(List<Alert> Items);

    private sealed record Preview(decimal ExpectedCash);

    private sealed record Closing(string Status);

    [Fact]
    public async Task ApprovedInvoice_WhoseCustomerWasSuspended_IsExecutionFailed_WithTheDecisionKeptAndAudited()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep2");
        var supervisor = await factory.CreateClientForAsync("sup1");
        var (customer, visitId) = await OpenVisitAsync(rep, ct);
        var catalog = (await rep.GetFromJsonAsync<Catalog>($"/api/v1/sales/sell-catalog/{customer.Id}", ct))!;
        var discount = catalog.RepMaxDiscount + 2;
        var item = catalog.Items.Where(i => i.VanQuantity >= 2 && i.Price * (1 - (discount / 100)) >= i.MinPrice).MinBy(i => i.VanQuantity);
        item.ShouldNotBeNull("يلزم صنف في السيارة يقبل خصماً فوق صلاحية المندوب");

        // فاتورة بكل ما في السيارة من الصنف وبخصم يتجاوز الصلاحية: تنتظر الاعتماد ولا تمس المخزون
        var pending = await SellAsync(rep, customer.Id, item.ProductId, item.VanQuantity, discount, ct);
        pending.Status.ShouldBe("PendingApproval");
        await ApprovalExecution.OpenedAsync(supervisor, pending.Id, ct);

        // D7.2 (F7.3): الكمية محجوزة للمعلّقة، فلا تُباع منها وحدة قبل القرار (كان هذا البيع ينجح ثم يتعذر الاعتماد)
        using (var refused = new HttpRequestMessage(HttpMethod.Post, "/api/v1/sales/invoices")
        {
            Content = JsonContent.Create(new { documentId = Guid.NewGuid(), customerId = customer.Id, paymentType = "Cash", lines = new[] { new { productId = item.ProductId, quantity = 1m, discountPercent = 0m } } }),
        })
        {
            refused.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            (await rep.SendAsync(refused, ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        }

        // وقبل القرار يُوقَف العميل، فيعيد الاعتماد فحصه حين يُنفَّذ (F7.4)
        await ScalarAsync($"UPDATE crm.Customers SET Status = N'Suspended' WHERE Id = '{customer.Id}'; SELECT 1", ct);

        // القرار يُحفظ ويُرد فوراً، وتنفيذه يليه (كان المحرك يرفض القرار نفسه ويُبقي الطلب معلّقاً)
        var response = await supervisor.PostAsJsonAsync($"/api/v1/sales/invoices/{pending.Id}/approve", new { note = "عميل استراتيجي" }, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var decision = (await response.Content.ReadFromJsonAsync<Decision>(ct))!;
        decision.Status.ShouldBe("Approved");
        decision.Final.ShouldBeTrue();
        decision.Execution.ShouldBe("Pending");

        // ثم يتعذر التنفيذ بسببه: الطلب معتمد بقراره، والمستند والمخزون كما هما
        var request = await ApprovalExecution.WaitAsync(supervisor, pending.Id, ct);
        request.Id.ShouldBe(decision.RequestId);
        request.Status.ShouldBe("Approved");
        request.Execution.ShouldBe("Failed");
        request.ExecutionError.ShouldNotBeNull().ShouldContain("موقوف");
        await ScalarAsync($"UPDATE crm.Customers SET Status = N'Active' WHERE Id = '{customer.Id}'; SELECT 1", ct);
        request.Steps.Select(s => s.Action).ShouldBe(["Submitted", "Approved", "ExecutionFailed"]);
        var invoice = (await rep.GetFromJsonAsync<Invoice>($"/api/v1/sales/invoices/{pending.Id}", ct))!;
        invoice.Status.ShouldBe("PendingApproval");
        invoice.Number.ShouldBeNull();
        (await VanQtyAsync(rep, item.ProductId, ct)).ShouldBe(item.VanQuantity);

        // القرار مُدقَّق باسم المعتمِد، والتعذر مُدقَّق بالنظام
        (await ScalarAsync(
            $"SELECT COUNT(*) FROM gov.AuditLogs WHERE EntityType = N'ApprovalRequest' AND EntityId = N'{request.Id}' AND UserName <> N'system' AND ChangedColumns LIKE N'%DecidedAtUtc%'", ct))
            .ShouldBe(1);
        (await ScalarAsync(
            $"SELECT COUNT(*) FROM gov.AuditLogs WHERE EntityType = N'ApprovalRequest' AND EntityId = N'{request.Id}' AND UserName = N'system' AND ChangedColumns LIKE N'%ExecutionError%'", ct))
            .ShouldBe(1);

        // المنشئ يُبلَّغ بالتعذر وسببه، فيلغي فاتورته المعلّقة ويغلق يومه
        await EventuallyAsync(async () => (await rep.GetFromJsonAsync<Feed>("/api/v1/notify/alerts", ct))!.Items.Any(a => a.Kind == "approval.failed"), ct);
        (await rep.PostAsync($"/api/v1/sales/invoices/{pending.Id}/cancel", null, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await CloseDayAsync(rep, visitId, ct);
    }

    [Fact]
    public async Task RedeliveredDecision_DoesNotRepeatTheEffect()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep2");
        var supervisor = await factory.CreateClientForAsync("sup1");
        var (customer, visitId) = await OpenVisitAsync(rep, ct);
        var catalog = (await rep.GetFromJsonAsync<Catalog>($"/api/v1/sales/sell-catalog/{customer.Id}", ct))!;
        var discount = catalog.RepMaxDiscount + 2;
        var item = catalog.Items.First(i => i.VanQuantity >= 2 && i.Price * (1 - (discount / 100)) >= i.MinPrice);

        // فاتورة نقدية بخصم فوق الصلاحية: اعتمادها يرحّلها برقم، ويخصم المخزون، ويصدر سند قبض تلقائياً
        var pending = await SellAsync(rep, customer.Id, item.ProductId, 1, discount, ct);
        pending.Status.ShouldBe("PendingApproval");
        await ApprovalExecution.OpenedAsync(supervisor, pending.Id, ct);
        (await supervisor.PostAsJsonAsync($"/api/v1/sales/invoices/{pending.Id}/approve", new { note = (string?)null }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var request = await ApprovalExecution.WaitAsync(supervisor, pending.Id, ct);
        request.Execution.ShouldBe("Executed");
        request.Steps.Select(s => s.Action).ShouldBe(["Submitted", "Approved", "Executed"]);

        var number = (await rep.GetFromJsonAsync<Invoice>($"/api/v1/sales/invoices/{pending.Id}", ct))!.Number.ShouldNotBeNull();
        var van = await VanQtyAsync(rep, item.ProductId, ct);
        van.ShouldBe(item.VanQuantity - 1);
        await EffectCountsShouldBeOneAsync(pending.Id, ct);

        var message = await ScalarGuidAsync(
            $"SELECT Id FROM gov.OutboxMessages WHERE Type LIKE N'%ApprovalDecidedEvent%' AND Content LIKE N'%{request.Id}%'", ct);

        // 1) الحدث يُعاد والطلب منفّذ: يُتجاهل
        await ExecuteAsync($"UPDATE gov.OutboxMessages SET ProcessedOnUtc = NULL WHERE Id = '{message}'", ct);
        await EventuallyAsync(async () => await ScalarAsync($"SELECT COUNT(*) FROM gov.OutboxMessages WHERE Id = '{message}' AND ProcessedOnUtc IS NOT NULL", ct) == 1, ct);

        // 2) أسوأ الحالات: طبّقت المبيعات الأثر ثم انقطع الخادم قبل أن يُسجَّل «منفّذ»، فيُعاد الحدث والطلب ينتظر التنفيذ
        await ExecuteAsync(
            $"""
             DELETE FROM gov.ApprovalSteps WHERE RequestId = '{request.Id}' AND Action = N'Executed';
             UPDATE gov.ApprovalRequests SET Execution = N'Pending', ExecutedAtUtc = NULL WHERE Id = '{request.Id}';
             UPDATE gov.OutboxMessages SET ProcessedOnUtc = NULL WHERE Id = '{message}';
             """,
            ct);
        var again = await ApprovalExecution.WaitAsync(supervisor, pending.Id, ct);
        again.Execution.ShouldBe("Executed");

        // الأثر لم يتكرر: الرقم نفسه، والمخزون خُصم مرة، وسند قبض واحد
        (await rep.GetFromJsonAsync<Invoice>($"/api/v1/sales/invoices/{pending.Id}", ct))!.Number.ShouldBe(number);
        (await VanQtyAsync(rep, item.ProductId, ct)).ShouldBe(van);
        await EffectCountsShouldBeOneAsync(pending.Id, ct);

        await CloseDayAsync(rep, visitId, ct);
    }

    private static async Task EffectCountsShouldBeOneAsync(Guid invoiceId, CancellationToken ct)
    {
        (await ScalarAsync($"SELECT COUNT(*) FROM inv.Movements WHERE DocumentId = '{invoiceId}'", ct)).ShouldBe(1);
        (await ScalarAsync($"SELECT COUNT(*) FROM sales.ReceiptAllocations WHERE InvoiceId = '{invoiceId}'", ct)).ShouldBe(1);
    }

    private static async Task<(Customer Customer, Guid VisitId)> OpenVisitAsync(HttpClient rep, CancellationToken ct)
    {
        var day = (await rep.GetFromJsonAsync<Day>("/api/v1/field/me/day", ct))!;
        var customer = day.Customers.First(c => c.Latitude.HasValue);
        var at = new { latitude = customer.Latitude!.Value, longitude = customer.Longitude!.Value, accuracyMeters = 8.0, isMocked = false };
        (await rep.PostAsJsonAsync("/api/v1/field/me/trip/start", new { position = at }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var visit = await rep.PostAsJsonAsync("/api/v1/field/me/visits", new { customerId = customer.Id, position = at }, ct);
        visit.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (customer, await visit.Content.ReadFromJsonAsync<Guid>(ct));
    }

    private static async Task CloseDayAsync(HttpClient rep, Guid visitId, CancellationToken ct)
    {
        (await rep.PostAsJsonAsync($"/api/v1/field/me/visits/{visitId}/checkout", new { outcome = "Sale" }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var preview = (await rep.GetFromJsonAsync<Preview>("/api/v1/field/me/closing", ct))!;
        var closing = await rep.PostAsJsonAsync("/api/v1/field/me/closing", new { actualCash = preview.ExpectedCash }, ct);
        closing.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await closing.Content.ReadFromJsonAsync<Closing>(ct))!.Status.ShouldBe("Closed");
    }

    private static async Task<Created> SellAsync(HttpClient rep, Guid customerId, Guid productId, decimal quantity, decimal discount, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/sales/invoices")
        {
            Content = JsonContent.Create(new { documentId = Guid.NewGuid(), customerId, paymentType = "Cash", lines = new[] { new { productId, quantity, discountPercent = discount } } }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await rep.SendAsync(request, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<Created>(ct))!;
    }

    private static async Task<decimal> VanQtyAsync(HttpClient client, Guid productId, CancellationToken ct) =>
        (await client.GetFromJsonAsync<MyVan>("/api/v1/inventory/my-van", ct))!.Stock.SingleOrDefault(b => b.ProductId == productId)?.Quantity ?? 0;

    private static async Task EventuallyAsync(Func<Task<bool>> condition, CancellationToken ct)
    {
        for (var i = 0; i < 120; i++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(250, ct);
        }

        throw new TimeoutException("لم يتحقق الشرط خلال 30 ثانية.");
    }

    private static async Task ExecuteAsync(string sql, CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<int> ScalarAsync(string sql, CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        return (int)(await command.ExecuteScalarAsync(ct))!;
    }

    private static async Task<Guid> ScalarGuidAsync(string sql, CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        var value = await command.ExecuteScalarAsync(ct);
        value.ShouldNotBeNull("لا حدث قرار في الـ Outbox لهذا الطلب");
        return (Guid)value;
    }
}
