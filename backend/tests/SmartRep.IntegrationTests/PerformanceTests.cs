using System.Net;
using System.Net.Http.Json;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// أداء المناديب (الدورة S8): كشف تحايل الأهداف (FR-28) بحكم واحد للمندوب مهما كان الناظر وبجسر هامش متطابق،
/// وملاحظات أداء المشرف (FR-39 / UC-29) بنطاقها ودورتها: كتابة ← اطلاع ورد ← إغلاق، مع إشعار الطرف الآخر.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PerformanceTests(SmartRepApiFactory factory)
{
    private sealed record Assessment(
        decimal Target, decimal Actual, decimal CashAchievement, decimal MixAchievement, decimal Gap, decimal ExpectedMargin, decimal RealizedMargin,
        decimal MixLoss, decimal ItemLoss, decimal PriceLoss, string Verdict, List<string> Reasons);

    private sealed record IntegrityRow(Guid RepId, string RepName, bool Approved, Assessment Assessment);

    private sealed record IntegrityReport(DateOnly Month, bool IsCurrent, List<DateOnly> Months, decimal BenchmarkMargin, List<IntegrityRow> Rows);

    private sealed record RepSummary(Guid RepId, string RepName, int Total, int Open);

    private sealed record Note(Guid Id, Guid RepId, string Kind, string Status, string? RepReply, string? Outcome, bool Overdue);

    private sealed record Notice(string Kind, string Title, string? Screen);

    private sealed record Feed(List<Notice> Items);

    [Fact]
    public async Task TargetIntegrity_GivesOneVerdictPerRep_WhoeverLooks_AndTheMarginBridgeReconciles()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");
        var supervisor = await factory.CreateClientForAsync("sup1");
        var rep = await factory.CreateClientForAsync("rep1");

        // الشهر الافتراضي آخر شهر مكتمل له أهداف (مزروعة من مبيعات الشهر قبله بسياسة الهامش)
        var all = (await manager.GetFromJsonAsync<IntegrityReport>("/api/v1/profit/target-integrity", ct))!;
        all.IsCurrent.ShouldBeFalse();
        all.Rows.Count.ShouldBe(4);
        all.Rows.ShouldAllBe(r => r.Approved);

        var team = (await supervisor.GetFromJsonAsync<IntegrityReport>("/api/v1/profit/target-integrity", ct))!;
        team.Rows.Count.ShouldBe(2);
        team.BenchmarkMargin.ShouldBe(all.BenchmarkMargin); // المرجع هامش الشركة لا هامش نطاق الناظر
        foreach (var row in team.Rows)
        {
            var same = all.Rows.Single(r => r.RepId == row.RepId).Assessment;
            row.Assessment.Verdict.ShouldBe(same.Verdict);
            row.Assessment.MixLoss.ShouldBe(same.MixLoss);
            row.Assessment.PriceLoss.ShouldBe(same.PriceLoss);
        }

        foreach (var a in all.Rows.Select(r => r.Assessment))
        {
            a.MixAchievement.ShouldBeLessThanOrEqualTo(100);
            a.Gap.ShouldBe(Math.Min(a.CashAchievement, 100) - a.MixAchievement, 0.11m);

            // (هامش الهدف − المحقق) × المبيعات = أثر الفئات + أثر الأصناف + أثر السعر (بتقريب الهامش لعُشر نقطة)
            var bridge = (a.ExpectedMargin - a.RealizedMargin) / 100 * a.Actual;
            (a.MixLoss + a.ItemLoss + a.PriceLoss).ShouldBe(bridge, a.Actual * 0.001m);
            a.Reasons.ShouldNotBeEmpty();
        }

        (await rep.GetAsync("/api/v1/profit/target-integrity", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task PerformanceNote_IsScoped_AndRunsItsLifecycle_WithNotifications()
    {
        var ct = TestContext.Current.CancellationToken;
        var supervisor = await factory.CreateClientForAsync("sup2");
        var otherSupervisor = await factory.CreateClientForAsync("sup1");
        var manager = await factory.CreateClientForAsync("salesmgr");
        var rep = await factory.CreateClientForAsync("rep3");
        var otherRep = await factory.CreateClientForAsync("rep1");

        var reps = (await supervisor.GetFromJsonAsync<List<RepSummary>>("/api/v1/notify/notes/summary", ct))!;
        reps.Select(r => r.RepName).ShouldBe(["سالم الحداد", "ياسر المقطري"], ignoreOrder: true);
        var salem = reps.Single(r => r.RepName == "سالم الحداد");
        var managerReps = (await manager.GetFromJsonAsync<List<RepSummary>>("/api/v1/notify/notes/summary", ct))!;
        var ahmed = managerReps.Single(r => r.RepName == "أحمد الشامي");

        // خارج النطاق، ومن غير صلاحية، وموعد متابعة في الماضي
        (await supervisor.PostAsJsonAsync("/api/v1/notify/notes", new { repId = ahmed.RepId, kind = "Praise", topic = "Sales", body = "x" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await rep.PostAsJsonAsync("/api/v1/notify/notes", new { repId = ahmed.RepId, kind = "Praise", topic = "Sales", body = "x" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await supervisor.PostAsJsonAsync("/api/v1/notify/notes", new { repId = salem.RepId, kind = "Coaching", topic = "Mix", body = "x", followUpOn = new DateOnly(2020, 1, 1) }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var followUp = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7);
        var created = await supervisor.PostAsJsonAsync("/api/v1/notify/notes", new
        {
            repId = salem.RepId, kind = "Coaching", topic = "Profitability", body = "هامشك أقل من هامش الشركة للأصناف نفسها؛ راجع قوائم أسعار عملائك.",
            reference = "كشف الأهداف", followUpOn = followUp,
        }, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.OK);
        var noteId = await created.Content.ReadFromJsonAsync<Guid>(ct);

        // يصل المندوب فوراً، ولا يراه مندوب آخر ولا مشرف فريق آخر، ويراه مدير المبيعات
        var feed = (await rep.GetFromJsonAsync<Feed>("/api/v1/notify/alerts", ct))!;
        feed.Items.ShouldContain(n => n.Kind == "performance-note" && n.Screen == "my.notes");
        (await rep.GetFromJsonAsync<List<Note>>("/api/v1/notify/notes/mine", ct))!.ShouldContain(n => n.Id == noteId && n.Status == "Open");
        (await otherRep.GetFromJsonAsync<List<Note>>("/api/v1/notify/notes/mine", ct))!.ShouldNotContain(n => n.Id == noteId);
        (await otherSupervisor.GetFromJsonAsync<List<Note>>("/api/v1/notify/notes", ct))!.ShouldNotContain(n => n.Id == noteId);
        (await manager.GetFromJsonAsync<List<Note>>("/api/v1/notify/notes", ct))!.ShouldContain(n => n.Id == noteId);
        (await rep.GetAsync("/api/v1/notify/notes", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // الاطلاع للمندوب وحده ومرة واحدة، ويُشعر الكاتب
        (await supervisor.PostAsJsonAsync($"/api/v1/notify/notes/{noteId}/ack", new { text = "x" }, ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await rep.PostAsJsonAsync($"/api/v1/notify/notes/{noteId}/ack", new { text = "سأراجعها مع المشرف" }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await rep.PostAsJsonAsync($"/api/v1/notify/notes/{noteId}/ack", new { text = "مرة ثانية" }, ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await supervisor.GetFromJsonAsync<Feed>("/api/v1/notify/alerts", ct))!.Items.ShouldContain(n => n.Kind == "performance-note-ack");

        // الإغلاق للمشرف في النطاق لا للمندوب ولا لمشرف فريق آخر
        (await rep.PostAsJsonAsync($"/api/v1/notify/notes/{noteId}/resolve", new { text = "x" }, ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await otherSupervisor.PostAsJsonAsync($"/api/v1/notify/notes/{noteId}/resolve", new { text = "x" }, ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await supervisor.PostAsJsonAsync($"/api/v1/notify/notes/{noteId}/resolve", new { text = "تحسن الهامش" }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var final = (await rep.GetFromJsonAsync<List<Note>>("/api/v1/notify/notes/mine", ct))!.Single(n => n.Id == noteId);
        final.Status.ShouldBe("Resolved");
        final.RepReply.ShouldBe("سأراجعها مع المشرف");
        final.Outcome.ShouldBe("تحسن الهامش");
    }
}
