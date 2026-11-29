using System.Net;
using System.Net.Http.Json;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// عملاء الـ API الخارجيون (FR-42، BR-21): مسؤول التقنية وحده يصدرهم، والمفتاح يظهر مرة واحدة؛ العميل يسحب دفعات الأيام
/// المغلقة بنطاقه فقط، ويؤكد ترحيل الدفعة مرة واحدة (التكرار يعيد المرجع الأول)، ويفقد الوصول فور تدوير مفتاحه أو إلغائه.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ApiClientTests(SmartRepApiFactory factory)
{
    private sealed record Issued(Guid Id, string Name, string Key, string KeyPrefix);

    private sealed record Ping(Guid ClientId, string Client, List<string> Scopes);

    private sealed record Board(List<DateOnly> MissingDays, List<BoardBatch> Batches);

    private sealed record BoardBatch(Guid Id, string Status, string? ErpReference, string? AcknowledgedBy);

    private sealed record ExportResult(Guid BatchId, string Status, int Lines);

    private sealed record Summary(Guid Id, string Status, int Lines);

    private sealed record BatchLine(string DocumentType, string DocumentNumber, decimal Amount);

    private sealed record Batch(Guid Id, string Status, List<BatchLine> Lines);

    private sealed record Ack(Guid Id, string Status, string ErpReference, bool AlreadyPosted);

    private sealed record ClientRow(Guid Id, string Status, long UsageCount, DateTime? LastUsedAtUtc);

    private sealed record Clients(List<ClientRow> Items);

    [Fact]
    public async Task ExternalClient_PullsClosedBatches_AcknowledgesOnce_AndLosesAccessWhenRotatedOrRevoked()
    {
        var ct = TestContext.Current.CancellationToken;
        var it = await factory.CreateClientForAsync("itadmin");
        var manager = await factory.CreateClientForAsync("salesmgr");

        // الإدارة لمسؤول التقنية وحده، والنطاق إلزامي
        (await manager.GetAsync("/api/v1/integration/clients", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await it.PostAsJsonAsync("/api/v1/integration/clients", new { name = "ERP بلا نطاق", scopes = Array.Empty<string>() }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var reader = await IssueAsync(it, "ERP للقراءة", ["batches.read"], ct);
        var full = await IssueAsync(it, "ERP المالية", ["batches.read", "batches.ack"], ct);
        reader.Key.ShouldStartWith($"srk_{reader.KeyPrefix}_");

        // المفتاح لا يظهر بعد إصداره: القائمة تحمل المقدمة فقط
        var listed = await it.GetStringAsync("/api/v1/integration/clients", ct);
        listed.ShouldContain(reader.KeyPrefix);
        listed.ShouldNotContain(reader.Key);

        // بلا مفتاح، أو بمفتاح محرّف، أو بجلسة مستخدم: مرفوض
        (await factory.CreateClient().GetAsync("/api/v1/external/ping", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await External(reader.Key[..^3] + "xyz").GetAsync("/api/v1/external/ping", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await it.GetAsync("/api/v1/external/ping", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var ping = (await External(reader.Key).GetFromJsonAsync<Ping>("/api/v1/external/ping", ct))!;
        ping.ClientId.ShouldBe(reader.Id);
        ping.Scopes.ShouldBe(["batches.read"]);

        // دفعة يوم مغلق فيه مستندات: ERP غير متاح في الاختبار فتبقى معلّقة بانتظار السحب
        var board = (await it.GetFromJsonAsync<Board>("/api/v1/erp/board", ct))!;
        var day = board.MissingDays.Max();
        var exported = (await (await it.PostAsJsonAsync("/api/v1/erp/export", new { date = day }, ct)).Content.ReadFromJsonAsync<List<ExportResult>>(ct))!;
        var batchId = exported.First(r => r.BatchId != Guid.Empty && r.Lines > 0).BatchId;

        var pending = (await External(reader.Key).GetFromJsonAsync<List<Summary>>($"/api/v1/external/batches?since={day:yyyy-MM-dd}&status=Pending", ct))!;
        var summary = pending.Single(b => b.Id == batchId);
        var batch = (await External(reader.Key).GetFromJsonAsync<Batch>($"/api/v1/external/batches/{batchId}", ct))!;
        batch.Lines.Count.ShouldBe(summary.Lines);
        batch.Lines.ShouldAllBe(l => l.DocumentNumber.Length > 0);

        // التأكيد يحتاج نطاقه، ومرة واحدة: الثاني يعيد المرجع الأول (BR-21)
        (await External(reader.Key).PostAsJsonAsync($"/api/v1/external/batches/{batchId}/ack", new { erpReference = "JV-T-1" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var first = (await (await External(full.Key).PostAsJsonAsync($"/api/v1/external/batches/{batchId}/ack", new { erpReference = "JV-T-1" }, ct))
            .Content.ReadFromJsonAsync<Ack>(ct))!;
        first.Status.ShouldBe("Posted");
        first.AlreadyPosted.ShouldBeFalse();
        var again = (await (await External(full.Key).PostAsJsonAsync($"/api/v1/external/batches/{batchId}/ack", new { erpReference = "JV-T-2" }, ct))
            .Content.ReadFromJsonAsync<Ack>(ct))!;
        again.AlreadyPosted.ShouldBeTrue();
        again.ErpReference.ShouldBe("JV-T-1");

        var after = (await it.GetFromJsonAsync<Board>("/api/v1/erp/board", ct))!.Batches.Single(b => b.Id == batchId);
        after.Status.ShouldBe("Posted");
        after.ErpReference.ShouldBe("JV-T-1");
        after.AcknowledgedBy.ShouldBe(full.Name);

        // التدوير يُبطل المفتاح السابق فوراً
        var rotated = (await (await it.PostAsync($"/api/v1/integration/clients/{full.Id}/rotate", null, ct)).Content.ReadFromJsonAsync<Issued>(ct))!;
        (await External(full.Key).GetAsync("/api/v1/external/ping", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await External(rotated.Key).GetAsync("/api/v1/external/ping", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // الإلغاء نهائي بسببه
        (await it.PostAsJsonAsync($"/api/v1/integration/clients/{reader.Id}/revoke", new { reason = "" }, ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await it.PostAsJsonAsync($"/api/v1/integration/clients/{reader.Id}/revoke", new { reason = "انتهى الاختبار" }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await External(reader.Key).GetAsync("/api/v1/external/ping", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await it.PostAsJsonAsync($"/api/v1/integration/clients/{reader.Id}/revoke", new { reason = "مرة ثانية" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        var clients = (await it.GetFromJsonAsync<Clients>("/api/v1/integration/clients", ct))!;
        clients.Items.Single(c => c.Id == reader.Id).Status.ShouldBe("Revoked");
        var used = clients.Items.Single(c => c.Id == full.Id);
        used.UsageCount.ShouldBeGreaterThanOrEqualTo(3);
        used.LastUsedAtUtc.ShouldNotBeNull();
    }

    private static async Task<Issued> IssueAsync(HttpClient it, string name, string[] scopes, CancellationToken ct)
    {
        var response = await it.PostAsJsonAsync("/api/v1/integration/clients", new { name, scopes, expiresInDays = 30 }, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<Issued>(ct))!;
    }

    private HttpClient External(string key)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", key);
        return client;
    }
}
