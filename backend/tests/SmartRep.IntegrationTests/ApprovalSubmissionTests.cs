using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// F2.2b (S4، NFR-07، القرار D9.1): طلب الاعتماد يُرسل ذرياً من المستند. المستند يرفع حدث «طُلب الاعتماد» ويُحفظ معه في
/// معاملته، وإلغاؤه يرفع «سُحب الطلب» كذلك؛ ثم يفتح المحرك الطلب أو يلغيه في الخلفية عبر الـ Outbox. فإن تعطلت الحوكمة
/// بعد حفظ المستند لا يبقى معلّقاً بلا طلب، وإن لم يُحفظ المستند لا طلب له.
/// <para>العطل يُصطنع بقيد مؤقت في القاعدة يرفض صف هذا الاختبار وحده، ثم يُزال.</para>
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ApprovalSubmissionTests(SmartRepApiFactory factory)
{
    private sealed record Custody(Guid Id, string Status);

    private sealed record Territory(Guid Id, bool IsActive);

    private sealed record Territories(List<Territory> Items);

    private sealed record CatalogItem(Guid ProductId, decimal Available);

    private sealed record Catalog(List<CatalogItem> Items);

    private sealed record OrderResult(Guid Id, string? Number, string Status);

    private sealed record OrderDetail(string Status);

    [Fact]
    public async Task SavedDocument_GetsItsRequest_OnceGovernanceRecovers_AndOnlyOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep4");
        var supervisor = await factory.CreateClientForAsync("sup2");
        var marker = Guid.NewGuid().ToString("N")[..10];
        var fault = $"CK_Test_Submit_{marker}";

        // الحوكمة ترفض فتح هذا الطلب: كان المستند يُحفظ ثم يفشل الإرسال بعده فيبقى معلّقاً بلا طلب (500)
        await ExecuteAsync($"ALTER TABLE gov.ApprovalRequests WITH NOCHECK ADD CONSTRAINT {fault} CHECK (Reason NOT LIKE N'%{marker}%')", ct);
        Guid custodyId;
        try
        {
            var response = await rep.PostAsJsonAsync("/api/v1/field/custodies", new { kind = "Cash", title = $"سلفة طوارئ {marker}", amount = 50_000 }, ct);
            response.StatusCode.ShouldBe(HttpStatusCode.Created);
            custodyId = await response.Content.ReadFromJsonAsync<Guid>(ct);
            (await rep.GetFromJsonAsync<List<Custody>>("/api/v1/field/custodies", ct))!.Single(c => c.Id == custodyId).Status.ShouldBe("PendingApproval");

            // الحدث محفوظ مع المستند، وحاول المحرك فتح الطلب وفشل؛ فلا طلب بعد
            await EventuallyAsync(async () => await ScalarAsync(OutboxSql("field", "ApprovalRequestedEvent", custodyId, "Attempts >= 1 AND ProcessedOnUtc IS NULL"), ct) == 1, ct);
            (await ScalarAsync($"SELECT COUNT(*) FROM gov.ApprovalRequests WHERE SourceId = '{custodyId}'", ct)).ShouldBe(0);
        }
        finally
        {
            await ExecuteAsync($"ALTER TABLE gov.ApprovalRequests DROP CONSTRAINT IF EXISTS {fault}", ct);
        }

        // تعافت الحوكمة: يُعاد الحدث فيُفتح الطلب بمستواه وخطوة تقديمه
        var request = await ApprovalExecution.OpenedAsync(supervisor, custodyId, ct);
        request.Type.ShouldBe("Custody");
        request.Status.ShouldBe("Pending");
        request.Steps.Select(s => s.Action).ShouldBe(["Submitted"]);

        // الحدث نفسه إن أُعيد لا يفتح طلباً ثانياً
        await ExecuteAsync($"UPDATE field.OutboxMessages SET ProcessedOnUtc = NULL WHERE {OutboxWhere("ApprovalRequestedEvent", custodyId)}", ct);
        await EventuallyAsync(async () => await ScalarAsync(OutboxSql("field", "ApprovalRequestedEvent", custodyId, "ProcessedOnUtc IS NOT NULL"), ct) == 1, ct);
        (await ScalarAsync($"SELECT COUNT(*) FROM gov.ApprovalRequests WHERE SourceId = '{custodyId}'", ct)).ShouldBe(1);

        // يُرفض فيُغلق المستند، فلا يبقى معلّقاً بعد الاختبار
        (await supervisor.PostAsJsonAsync($"/api/v1/gov/approvals/{request.Id}/decide", new { decision = "Reject", note = "اختبار إرسال ذري" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ApprovalExecution.WaitAsync(supervisor, custodyId, ct)).Execution.ShouldBe("Executed");
        (await rep.GetFromJsonAsync<List<Custody>>("/api/v1/field/custodies", ct))!.Single(c => c.Id == custodyId).Status.ShouldBe("Rejected");
    }

    [Fact]
    public async Task CancelledDocument_WithdrawsItsRequest_EvenIfGovernanceFailedAtThatMoment()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");
        var partnerId = await CreatePartnerAsync(manager, $"وكيل سحب {Guid.NewGuid():N}"[..20], ct);
        var item = (await manager.GetFromJsonAsync<Catalog>($"/api/v1/distribution/catalog/{partnerId}", ct))!.Items.First(i => i.Available >= 5);
        var created = await (await manager.SendAsync(
                Keyed(HttpMethod.Post, "/api/v1/distribution/orders", new { partnerId, lines = new[] { new { productId = item.ProductId, quantity = 5 } } }), ct))
            .Content.ReadFromJsonAsync<OrderResult>(ct);
        created!.Status.ShouldBe("PendingApproval");
        var request = await ApprovalExecution.OpenedAsync(manager, created.Id, ct);

        // الحوكمة ترفض إلغاء هذا الطلب: كانت الطلبية تُلغى ثم يفشل الإلغاء بعدها فيبقى طلب معلّق لمستند ملغى (500)
        var fault = $"CK_Test_Withdraw_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync($"ALTER TABLE gov.ApprovalRequests WITH NOCHECK ADD CONSTRAINT {fault} CHECK (NOT (SourceId = '{created.Id}' AND Status = N'Cancelled'))", ct);
        try
        {
            (await manager.PostAsync($"/api/v1/distribution/orders/{created.Id}/cancel", null, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
            (await manager.GetFromJsonAsync<OrderDetail>($"/api/v1/distribution/orders/{created.Id}", ct))!.Status.ShouldBe("Cancelled");

            await EventuallyAsync(async () => await ScalarAsync(OutboxSql("dist", "ApprovalWithdrawnEvent", created.Id, "Attempts >= 1 AND ProcessedOnUtc IS NULL"), ct) == 1, ct);
            (await ScalarAsync($"SELECT COUNT(*) FROM gov.ApprovalRequests WHERE SourceId = '{created.Id}' AND Status = N'Pending'", ct)).ShouldBe(1);
        }
        finally
        {
            await ExecuteAsync($"ALTER TABLE gov.ApprovalRequests DROP CONSTRAINT IF EXISTS {fault}", ct);
        }

        // تعافت الحوكمة: يُعاد الحدث فيُلغى الطلب باسم من ألغى المستند، ولا يبقى ما يُقرَّر فيه
        await EventuallyAsync(
            async () => await ScalarAsync($"SELECT COUNT(*) FROM gov.ApprovalRequests WHERE Id = '{request.Id}' AND Status = N'Cancelled'", ct) == 1, ct);
        (await ScalarAsync(
                $"SELECT COUNT(*) FROM gov.ApprovalSteps WHERE RequestId = '{request.Id}' AND Action = N'Cancelled' AND ActorName <> N'النظام'", ct))
            .ShouldBe(1);
        (await manager.GetFromJsonAsync<List<ApprovalExecution.Request>>("/api/v1/gov/approvals?box=Pending", ct))!.ShouldNotContain(r => r.SourceId == created.Id);
    }

    [Fact]
    public async Task DocumentThatFailsToSave_LeavesNoEventAndNoRequest()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep4");
        var marker = Guid.NewGuid().ToString("N")[..10];
        var fault = $"CK_Test_Document_{marker}";

        await ExecuteAsync($"ALTER TABLE field.Custodies WITH NOCHECK ADD CONSTRAINT {fault} CHECK (Title NOT LIKE N'%{marker}%')", ct);
        try
        {
            var response = await rep.PostAsJsonAsync("/api/v1/field/custodies", new { kind = "Cash", title = $"سلفة لن تُحفظ {marker}", amount = 50_000 }, ct);
            response.IsSuccessStatusCode.ShouldBeFalse();
        }
        finally
        {
            await ExecuteAsync($"ALTER TABLE field.Custodies DROP CONSTRAINT IF EXISTS {fault}", ct);
        }

        // الحدث يُحفظ مع المستند أو لا يُحفظ: لا رسالة في الـ Outbox تفتح طلباً لمستند غير موجود
        (await ScalarAsync($"SELECT COUNT(*) FROM field.Custodies WHERE Title LIKE N'%{marker}%'", ct)).ShouldBe(0);
        (await ScalarAsync($"SELECT COUNT(*) FROM field.OutboxMessages WHERE Content LIKE N'%{marker}%'", ct)).ShouldBe(0);
        (await ScalarAsync($"SELECT COUNT(*) FROM gov.ApprovalRequests WHERE Reason LIKE N'%{marker}%'", ct)).ShouldBe(0);
    }

    private static string OutboxWhere(string eventType, Guid sourceId) => $"Type LIKE N'%{eventType}%' AND Content LIKE N'%{sourceId}%'";

    private static string OutboxSql(string schema, string eventType, Guid sourceId, string condition) =>
        $"SELECT COUNT(*) FROM {schema}.OutboxMessages WHERE {OutboxWhere(eventType, sourceId)} AND {condition}";

    private static async Task<Guid> CreatePartnerAsync(HttpClient manager, string name, CancellationToken ct)
    {
        var territories = (await manager.GetFromJsonAsync<Territories>("/api/v1/org/territories", ct))!.Items;

        // حد ائتمان صغير: أي طلبية تتجاوزه فتنتظر الاعتماد
        var response = await manager.PostAsJsonAsync("/api/v1/crm/partners", new
        {
            branchId = (Guid?)null,
            partner = new
            {
                name, kind = "Agent", territoryId = territories.First(t => t.IsActive).Id, contactPerson = "اختبار", phone = "770000000", city = "صنعاء",
                address = (string?)null, tradeDiscountPercent = 5, paymentTermDays = 30, creditLimit = 1_000,
                contractStart = DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(-1), contractEnd = (DateOnly?)null, notes = (string?)null,
                tiers = new[] { new { minQuantity = 1, bonusPercent = 1 } },
            },
        }, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await response.Content.ReadFromJsonAsync<Guid>(ct);
    }

    private static HttpRequestMessage Keyed(HttpMethod method, string url, object body) =>
        new(method, url) { Content = JsonContent.Create(body), Headers = { { "Idempotency-Key", Guid.NewGuid().ToString() } } };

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
}
