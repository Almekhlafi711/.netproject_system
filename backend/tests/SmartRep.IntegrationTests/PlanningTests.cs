using System.Net;
using System.Net.Http.Json;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// خطط السير والأهداف (الدورة S2): الخطة لا تشمل إلا عملاء المندوب، ومن أعدّها لا يعتمدها (BR-02)،
/// والمندوب لا يرى خطته إلا بعد نشرها، والهدف يُجمع من مزيج المنتجات.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PlanningTests(SmartRepApiFactory factory)
{
    private sealed record Rep(Guid RepId, string Name);

    private sealed record Customer(Guid Id, string Name, Guid? CurrentRepId);

    private sealed record Page<T>(List<T> Items, int TotalCount);

    private sealed record Plan(Guid Id, string Status, int StopsCount, bool CanApprove);

    private sealed record PlanDetail(Plan Plan, List<Stop> Stops);

    private sealed record Stop(Guid CustomerId, int Sequence, DateOnly Date);

    private sealed record DayRoute(Guid? PlanId, List<Stop> Stops);

    private sealed record Target(Guid Id, Guid RepId, decimal AmountTarget, decimal QuantityTarget, string Status, bool CanApprove);

    private sealed record Progress(
        decimal ActualAmount, decimal ActualQuantity, decimal AmountAchievement, decimal QuantityAchievement, decimal MixAchievement, decimal Pace, decimal OffTargetSales);

    private sealed record ProgressLine(string Category, decimal Amount, decimal ActualAmount, decimal Achievement);

    private sealed record TrackedTarget(Guid Id, Guid RepId, decimal AmountTarget, List<ProgressLine> Lines, Progress? Progress);

    private sealed record Assessment(decimal Actual, decimal MixAchievement);

    private sealed record IntegrityRow(Guid TargetId, Assessment Assessment);

    private sealed record Integrity(List<IntegrityRow> Rows);

    [Fact]
    public async Task RoutePlan_FullCycle_WithScopeAndSeparationOfDuties()
    {
        var ct = TestContext.Current.CancellationToken;
        var supervisor = await factory.CreateClientForAsync("sup2");
        var manager = await factory.CreateClientForAsync("salesmgr");

        var reps = await supervisor.GetFromJsonAsync<List<Rep>>("/api/v1/crm/assignments/reps", ct);
        var rep = reps!.First(r => r.Name == "سالم الحداد");
        var mine = await supervisor.GetFromJsonAsync<List<Customer>>($"/api/v1/planning/reps/{rep.RepId}/customers", ct);
        mine!.ShouldNotBeEmpty();
        var all = await manager.GetFromJsonAsync<Page<Customer>>("/api/v1/crm/customers?pageSize=200", ct);
        var foreign = all!.Items.First(c => c.CurrentRepId != null && c.CurrentRepId != rep.RepId);

        // يوم في المستقبل البعيد حتى لا يتعارض مع الخطط التجريبية
        var day = new DateOnly(2030, 3, 4);
        var created = await supervisor.PostAsJsonAsync("/api/v1/planning/plans", new { repId = rep.RepId, period = "Daily", startDate = day }, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var planId = await created.Content.ReadFromJsonAsync<Guid>(ct);

        // لا خطتان متداخلتان لنفس المندوب
        (await supervisor.PostAsJsonAsync("/api/v1/planning/plans", new { repId = rep.RepId, period = "Daily", startDate = day }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // عميل مندوب آخر مرفوض
        var bad = await supervisor.PutAsJsonAsync($"/api/v1/planning/plans/{planId}/stops",
            new { stops = new[] { new { date = day, sequence = 1, customerId = foreign.Id, purpose = "Sales" } } }, ct);
        bad.StatusCode.ShouldBeOneOf(HttpStatusCode.UnprocessableEntity, HttpStatusCode.NotFound);

        // الترتيب يُعاد ترقيمه 1، 2
        var stops = mine.Take(2).Select((c, i) => new { date = day, sequence = (i + 1) * 10, customerId = c.Id, purpose = "Sales" }).ToArray();
        (await supervisor.PutAsJsonAsync($"/api/v1/planning/plans/{planId}/stops", new { stops }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await supervisor.PostAsync($"/api/v1/planning/plans/{planId}/submit", null, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // المندوب لا يرى الخطة قبل نشرها
        var repClient = await factory.CreateClientForAsync("rep3");
        (await repClient.GetAsync($"/api/v1/planning/plans/{planId}", ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // المشرف لا يملك صلاحية الاعتماد، ومدير المبيعات يعتمد
        (await supervisor.PostAsJsonAsync($"/api/v1/planning/plans/{planId}/review", new { approve = true }, ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var detail = await manager.GetFromJsonAsync<PlanDetail>($"/api/v1/planning/plans/{planId}", ct);
        detail!.Plan.CanApprove.ShouldBeTrue();
        detail.Stops.Select(s => s.Sequence).ShouldBe([1, 2]);
        (await manager.PostAsJsonAsync($"/api/v1/planning/plans/{planId}/review", new { approve = true, note = "تمام" }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var route = await repClient.GetFromJsonAsync<DayRoute>($"/api/v1/planning/day?date={day:yyyy-MM-dd}", ct);
        route!.PlanId.ShouldBe(planId);
        route.Stops.Count.ShouldBe(2);

        // بعد النشر لا تعديل
        (await supervisor.PutAsJsonAsync($"/api/v1/planning/plans/{planId}/stops", new { stops }, ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Target_TotalsFromMix_AndCreatorCannotApprove()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");
        var reps = await manager.GetFromJsonAsync<List<Rep>>("/api/v1/crm/assignments/reps", ct);
        var rep = reps!.First(r => r.Name == "أحمد الشامي");
        var month = new DateOnly(2030, 5, 1);

        var saved = await manager.PutAsJsonAsync("/api/v1/planning/targets", new
        {
            repId = rep.RepId, month,
            mix = new[] { new { category = "ألبان", amount = 1_000_000, quantity = 100 }, new { category = "منظفات", amount = 500_000, quantity = 40 } },
        }, ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);

        var targets = await manager.GetFromJsonAsync<List<Target>>($"/api/v1/planning/targets?month={month:yyyy-MM-dd}", ct);
        var target = targets!.Single(t => t.RepId == rep.RepId);
        target.AmountTarget.ShouldBe(1_500_000);
        target.QuantityTarget.ShouldBe(140);
        target.CanApprove.ShouldBeFalse();

        // BR-02: من وضع الهدف لا يعتمده
        (await manager.PostAsync($"/api/v1/planning/targets/{target.Id}/approve", null, ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var gm = await factory.CreateClientForAsync("gm");
        (await gm.PostAsync($"/api/v1/planning/targets/{target.Id}/approve", null, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    /// <summary>
    /// متابعة الإنجاز (FR-08): المحقق من الفواتير المرحّلة صافياً من المرتجعات، والمزيج بحد أقصى هدف كل فئة؛ لشهر مكتمل الوتيرة 100%،
    /// ويطابق المحقق ومزيجه ما تحسبه الربحية من دفترها للهدف نفسه (مصدران مستقلان، رقم واحد).
    /// </summary>
    [Fact]
    public async Task TargetProgress_FromPostedSalesNetOfReturns_AgreesWithProfitability()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");
        var gm = await factory.CreateClientForAsync("gm");
        var reps = await manager.GetFromJsonAsync<List<Rep>>("/api/v1/crm/assignments/reps", ct);
        var rep = reps!.First(r => r.Name == "سالم الحداد");
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var month = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);

        // هدف الشهر الماضي من البيانات التجريبية إن وُجد (معتمد لا يُعدَّل)، وإلا نضعه
        var url = $"/api/v1/planning/targets?month={month:yyyy-MM-dd}";
        if (!(await manager.GetFromJsonAsync<List<TrackedTarget>>(url, ct))!.Any(t => t.RepId == rep.RepId))
        {
            (await manager.PutAsJsonAsync("/api/v1/planning/targets", new
            {
                repId = rep.RepId, month,
                mix = new[] { new { category = "ألبان", amount = 2_000_000, quantity = 200 }, new { category = "منظفات", amount = 1_000_000, quantity = 80 } },
            }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var targets = await manager.GetFromJsonAsync<List<TrackedTarget>>(url, ct);
        var target = targets!.Single(t => t.RepId == rep.RepId);
        var progress = target.Progress.ShouldNotBeNull();
        progress.Pace.ShouldBe(100);
        progress.ActualAmount.ShouldBeGreaterThan(0);
        (target.Lines.Sum(l => l.ActualAmount) + progress.OffTargetSales).ShouldBe(progress.ActualAmount, 2);
        var covered = target.Lines.Sum(l => Math.Min(Math.Max(0, l.ActualAmount), l.Amount));
        progress.MixAchievement.ShouldBe(Math.Round(covered / target.AmountTarget * 100, 1), 0.1m);
        progress.MixAchievement.ShouldBeLessThanOrEqualTo(100);

        // الربحية تحسب الهدف نفسه من دفترها (قيود الفواتير والمرتجعات حسب الفئة)
        Assessment? assessment = null;
        for (var i = 0; i < 60 && assessment?.Actual != progress.ActualAmount; i++)
        {
            var report = await gm.GetFromJsonAsync<Integrity>($"/api/v1/profit/target-integrity?month={month:yyyy-MM-dd}", ct);
            assessment = report!.Rows.FirstOrDefault(r => r.TargetId == target.Id)?.Assessment;
            if (assessment?.Actual != progress.ActualAmount)
            {
                await Task.Delay(500, ct);
            }
        }

        assessment.ShouldNotBeNull();
        assessment.Actual.ShouldBe(progress.ActualAmount, 2);
        assessment.MixAchievement.ShouldBe(progress.MixAchievement, 0.2m);
    }
}
