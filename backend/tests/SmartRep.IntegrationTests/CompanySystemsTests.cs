using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.Integration.Application.CompanySystems;
using SmartRep.Integration.Application.Outbound;
using SmartRep.Integration.Application.Sync;
using SmartRep.Integration.Domain.Outbound;
using SmartRep.Integration.Domain.Sync;
using SmartRep.IntegrationTests.Infrastructure;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.IntegrationTests;

/// <summary>
/// التكامل مع أنظمة الشركة (ADR-0004) على قاعدة حقيقية:
///  - المزامنة: ترقيم كامل، وتسجيل التشغيل، ونافذة التداخل، وعدم تجاوز السجل الفاشل، وثبات النقطة عند الانقطاع.
///  - الإرسال: المستند يدخل الطابور مرة واحدة، والقبول والرفض والفشل المؤقت والإعادة اليدوية.
///  - الصلاحيات: المتابعة لمسؤول التقنية، والتشغيل بإدارة التكامل، ولا أحد غيره.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class CompanySystemsTests(SmartRepApiFactory factory)
{
    private static readonly DateTime T0 = new(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc);

    private CompanySystemsHarness Harness => CompanySystemsHarness.For(factory);

    private static TestItem Item(string id, DateTime modified, bool invalid = false, bool active = true) =>
        new() { ExternalId = id, Name = "صنف " + id, ModifiedAtUtc = modified, Invalid = invalid, IsActive = active };

    private async Task<SyncRun> RunAsync(string feed, CancellationToken ct)
    {
        await using var scope = Harness.Host.Services.CreateAsyncScope();
        var orchestrator = scope.ServiceProvider.GetRequiredService<SyncOrchestrator>();
        var company = (await scope.ServiceProvider.GetRequiredService<IOrganizationDirectory>().GetCompanyIdsAsync(ct))[0];
        return (await orchestrator.RunAsync(company, orchestrator.Find(feed)!, "اختبار", ct))!;
    }

    private async Task<SyncState> StateAsync(string feed, CancellationToken ct)
    {
        await using var scope = Harness.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IIntegrationDbContext>();
        return await db.SyncStates.AsNoTracking().SingleAsync(s => s.Feed == feed, ct);
    }

    [Fact]
    public async Task FullSync_PagesThroughEverything_RecordsTheRun_AndAdvancesTheWatermark()
    {
        var ct = TestContext.Current.CancellationToken;
        Harness.Client.SetRecords("test.full",
            Item("full-1", T0), Item("full-2", T0.AddMinutes(10)), Item("full-3", T0.AddMinutes(20)),
            Item("full-4", T0.AddMinutes(30)), Item("full-5", T0.AddMinutes(40)));

        var run = await RunAsync("test.full", ct);

        run.Status.ShouldBe(SyncRunStatus.Succeeded);
        run.Pages.ShouldBe(3); // 5 سجلات بصفحات من 2
        run.Fetched.ShouldBe(5);
        run.Created.ShouldBe(5);
        run.SinceUtc.ShouldBeNull(); // أول مزامنة: كاملة
        Harness.Applier.Store.Keys.Count(k => k.StartsWith("full-", StringComparison.Ordinal)).ShouldBe(5);

        var state = await StateAsync("test.full", ct);
        state.WatermarkUtc.ShouldBe(T0.AddMinutes(40));
        state.LastStatus.ShouldBe(SyncRunStatus.Succeeded);

        // التشغيل التالي يطلب ما بعد النقطة ناقص التداخل: آخر سجل يعود «دون تغيير»، ولا يتكرر شيء
        var again = await RunAsync("test.full", ct);
        again.SinceUtc.ShouldBe(T0.AddMinutes(35));
        again.Fetched.ShouldBe(1);
        again.Unchanged.ShouldBe(1);
        again.Created.ShouldBe(0);
        (await StateAsync("test.full", ct)).WatermarkUtc.ShouldBe(T0.AddMinutes(40));
    }

    [Fact]
    public async Task Overlap_CatchesARecordCommittedLateWithAnOlderTimestamp()
    {
        var ct = TestContext.Current.CancellationToken;
        Harness.Client.SetRecords("test.overlap", Item("ov-1", T0), Item("ov-2", T0.AddMinutes(10)));
        (await RunAsync("test.overlap", ct)).Created.ShouldBe(2);

        // سجل حُفظ في المصدر متأخراً بوقت تعديل أقدم من النقطة بثلاث دقائق: نافذة التداخل تلتقطه
        Harness.Client.SetRecords("test.overlap", Item("ov-1", T0), Item("ov-2", T0.AddMinutes(10)), Item("ov-late", T0.AddMinutes(7)));
        var run = await RunAsync("test.overlap", ct);

        run.Created.ShouldBe(1);
        Harness.Applier.Store.ContainsKey("ov-late").ShouldBeTrue();
        (await StateAsync("test.overlap", ct)).WatermarkUtc.ShouldBe(T0.AddMinutes(10));
    }

    [Fact]
    public async Task FailedRecord_IsLogged_HoldsTheWatermarkBeforeIt_AndIsAppliedOnceFixed()
    {
        var ct = TestContext.Current.CancellationToken;
        Harness.Client.SetRecords("test.failure",
            Item("fail-1", T0), Item("fail-2", T0.AddMinutes(10), invalid: true), Item("fail-3", T0.AddMinutes(20)));

        var run = await RunAsync("test.failure", ct);

        run.Status.ShouldBe(SyncRunStatus.CompletedWithErrors);
        run.Created.ShouldBe(2);
        run.Failed.ShouldBe(1);
        (await StateAsync("test.failure", ct)).WatermarkUtc.ShouldBe(T0.AddMinutes(10).AddTicks(-1));

        await using (var scope = Harness.Host.Services.CreateAsyncScope())
        {
            var error = await scope.ServiceProvider.GetRequiredService<IIntegrationDbContext>().SyncRecordErrors.AsNoTracking()
                .SingleAsync(e => e.RunId == run.Id, ct);
            error.ExternalId.ShouldBe("fail-2");
            error.Reason.ShouldNotBeNullOrWhiteSpace();
        }

        // صُحّح السجل في المصدر (وقت تعديله كما هو): يُطلب من جديد لأن النقطة لم تتجاوزه، ويُطبَّق
        Harness.Client.SetRecords("test.failure",
            Item("fail-1", T0), Item("fail-2", T0.AddMinutes(10)), Item("fail-3", T0.AddMinutes(20)));
        var retry = await RunAsync("test.failure", ct);

        retry.Status.ShouldBe(SyncRunStatus.Succeeded);
        retry.Created.ShouldBe(1);
        Harness.Applier.Store.ContainsKey("fail-2").ShouldBeTrue();
        (await StateAsync("test.failure", ct)).WatermarkUtc.ShouldBe(T0.AddMinutes(20));
    }

    [Fact]
    public async Task Outage_FailsTheRun_KeepsTheWatermark_AndCountsConsecutiveFailures()
    {
        var ct = TestContext.Current.CancellationToken;
        Harness.Client.SetRecords("test.outage", Item("out-1", T0));
        (await RunAsync("test.outage", ct)).Status.ShouldBe(SyncRunStatus.Succeeded);

        Harness.Client.Unavailable = true;
        try
        {
            var failed = await RunAsync("test.outage", ct);
            failed.Status.ShouldBe(SyncRunStatus.Failed);
            failed.Error!.ShouldContain("انقطاع");

            var state = await StateAsync("test.outage", ct);
            state.WatermarkUtc.ShouldBe(T0);
            state.ConsecutiveFailures.ShouldBe(1);
            state.LastStatus.ShouldBe(SyncRunStatus.Failed);
        }
        finally
        {
            Harness.Client.Unavailable = false;
        }

        (await RunAsync("test.outage", ct)).Status.ShouldBe(SyncRunStatus.Succeeded);
        (await StateAsync("test.outage", ct)).ConsecutiveFailures.ShouldBe(0);
    }

    [Fact]
    public async Task Outbound_EnqueuesOnce_SendsWithIdempotencyKey_AndHandlesEveryOutcome()
    {
        var ct = TestContext.Current.CancellationToken;
        Guid accepted = Guid.NewGuid(), transient = Guid.NewGuid(), rejected = Guid.NewGuid();
        Harness.Client.SendBehaviour = key =>
            key == transient ? SendOutcome.Transient("مهلة") : key == rejected ? SendOutcome.Rejected("العميل غير موجود") : SendOutcome.Accepted("JV-" + key.ToString("N")[..6]);

        Guid company;
        await using (var scope = Harness.Host.Services.CreateAsyncScope())
        {
            company = (await scope.ServiceProvider.GetRequiredService<IOrganizationDirectory>().GetCompanyIdsAsync(ct))[0];
            var queue = scope.ServiceProvider.GetRequiredService<IOutboundQueue>();
            foreach (var id in new[] { accepted, transient, rejected })
            {
                var request = new OutboundRequest(company, SourceSystems.Sales, "invoices", "Invoice", id, "INV-" + id.ToString("N")[..6], new { number = id, total = 1500.25m });
                await queue.EnqueueAsync(request, ct);
                await queue.EnqueueAsync(request, ct); // الحدث المكرر لا يضيف المستند مرتين
            }

            await scope.ServiceProvider.GetRequiredService<OutboundDispatcher>().DispatchDueAsync(ct);
        }

        await using (var scope = Harness.Host.Services.CreateAsyncScope())
        {
            var documents = await scope.ServiceProvider.GetRequiredService<IIntegrationDbContext>().OutboundDocuments.AsNoTracking()
                .Where(d => d.DocumentId == accepted || d.DocumentId == transient || d.DocumentId == rejected)
                .ToDictionaryAsync(d => d.DocumentId, ct);

            documents.Count.ShouldBe(3);
            documents[accepted].Status.ShouldBe(OutboundStatus.Accepted);
            documents[accepted].ExternalReference.ShouldBe("JV-" + accepted.ToString("N")[..6]);
            documents[accepted].PayloadJson.ShouldContain("1500.25");
            documents[transient].Status.ShouldBe(OutboundStatus.Pending);
            documents[transient].NextAttemptAtUtc.ShouldBeGreaterThan(DateTime.UtcNow);
            documents[rejected].Status.ShouldBe(OutboundStatus.Rejected);
            documents[rejected].LastError.ShouldBe("العميل غير موجود");
        }

        // كل مستند أُرسل بمعرّفه مفتاحاً لمنع التكرار
        Harness.Client.Sent.Select(s => s.Key).ShouldContain(accepted);

        // إعادة المرفوض يدوياً بصلاحية إدارة التكامل
        var it = await LoginAsync("itadmin");
        Guid rejectedRow;
        await using (var scope = Harness.Host.Services.CreateAsyncScope())
        {
            rejectedRow = await scope.ServiceProvider.GetRequiredService<IIntegrationDbContext>().OutboundDocuments
                .Where(d => d.DocumentId == rejected).Select(d => d.Id).SingleAsync(ct);
        }

        (await it.PostAsync($"/api/v1/integration/outbound/{rejectedRow}/retry", null, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await it.PostAsync($"/api/v1/integration/outbound/{rejectedRow}/retry", null, ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Endpoints_AreForIntegrationAdmins_Only()
    {
        var ct = TestContext.Current.CancellationToken;
        var it = await factory.CreateClientForAsync("itadmin");

        (await it.GetAsync("/api/v1/integration/sync", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await it.GetAsync("/api/v1/integration/sync/runs", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await it.GetAsync("/api/v1/integration/sync/errors", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await it.GetAsync("/api/v1/integration/outbound", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // الخادم المشترك: المجالات التي لها نسخ (SimulatedSystems) هي المحاكي (متصلة)، وبقيتها غير مضبوطة بعد؛ الفحص يذكر
        // الخمسة كلها ولا يفشل
        var systems = (await it.GetFromJsonAsync<List<SystemHealth>>("/api/v1/integration/systems", ct))!;
        systems.Select(s => s.System).ShouldBe(SourceSystems.All, ignoreOrder: true);
        systems.Where(s => SmartRepApiFactory.SimulatedSystems.Contains(s.System)).Select(s => (s.System, s.Configured, s.Reachable))
            .ShouldBe(SmartRepApiFactory.SimulatedSystems.Select(s => (s, true, true)), ignoreOrder: true);
        systems.Where(s => !SmartRepApiFactory.SimulatedSystems.Contains(s.System)).ShouldAllBe(s => !s.Configured);

        (await it.PostAsJsonAsync("/api/v1/integration/sync/run", new { feed = "no.such.feed" }, ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await it.PostAsJsonAsync("/api/v1/integration/sync/run", new { feed = (string?)null }, ct)).StatusCode.ShouldBe(HttpStatusCode.Accepted);

        // لا أحد من الأدوار التجارية يرى التكامل أو يشغّله (BR-03 بالاتجاه المعاكس: التقنية للتقنيين)
        foreach (var user in new[] { "rep1", "sup1", "salesmgr", "finance", "gm", "admin" })
        {
            var client = await factory.CreateClientForAsync(user);
            (await client.GetAsync("/api/v1/integration/sync", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, user);
            (await client.PostAsJsonAsync("/api/v1/integration/sync/run", new { feed = (string?)null }, ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, user);
            (await client.GetAsync("/api/v1/integration/outbound", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, user);
        }
    }

    /// <summary>عميل مسجّل الدخول على خادم المحاكاة المستقل.</summary>
    private async Task<HttpClient> LoginAsync(string user)
    {
        var client = Harness.Host.CreateClient();
        var login = await SmartRepApiFactory.LoginAsync(client, user, SmartRepApiFactory.Password, "android", $"test-{user}-harness");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }
}
