using System.Net;
using System.Net.Http.Json;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// الربحية (الدورة S7): معاملات التكلفة بنسخ لا تعيد احتساب الماضي (BR-13، BR-14)، ومحرك التكلفة اللحظي
/// الذي يحمّل الفاتورة من حدث الترحيل في الخلفية (FR-24)، وإنذار الخسارة الفوري (BR-18)، واستبدال التقدير
/// بالتكلفة الفعلية عند إقفال الرحلة، ونطاق التقارير.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ProfitabilityTests(SmartRepApiFactory factory)
{
    private sealed record Version(Guid Id, decimal Value, DateOnly EffectiveFrom, DateOnly? EffectiveTo);

    private sealed record Parameter(string Key, Version? Current, Version? Upcoming, List<Version> History);

    private sealed record Statement(decimal GrossSales, decimal NetSales, decimal GrossProfit, decimal FieldEstimate, decimal Fuel, decimal TimeCost, decimal FixedCost, decimal NetProfit);

    private sealed record Overview(Statement Statement, int Invoices, List<object> Trend);

    private sealed record RankRow(string Name, Statement Statement, int SalesRank, int ProfitRank);

    private sealed record Ranking(List<RankRow> Rows, Statement Total);

    private sealed record EntryView(string Component, decimal Amount, string? Basis, List<string> Parameters);

    private sealed record AlertView(Guid Id, Guid InvoiceId, decimal NetProfit, string Reasons);

    private sealed record Detail(string Number, Statement Statement, bool Estimated, List<EntryView> Entries, List<object> Parameters, AlertView? Alert);

    private sealed record Alerts(int Open, List<AlertView> Items);

    private sealed record Customer(Guid Id, double? Latitude, double? Longitude);

    private sealed record Day(List<Customer> Customers);

    private sealed record Item(Guid ProductId, decimal Price, decimal VanQuantity);

    private sealed record Catalog(List<Item> Items);

    private sealed record Created(Guid Id, string Status);

    private sealed record Notice(string Kind, string Title);

    private sealed record Feed(List<Notice> Items);

    private sealed record ClosingPreview(decimal ExpectedCash);

    private sealed record ClosingResult(string Status);

    [Fact]
    public async Task CostParameters_AreVersioned_AndOnlyFinanceSetsThem()
    {
        var ct = TestContext.Current.CancellationToken;
        var finance = await factory.CreateClientForAsync("finance");
        var manager = await factory.CreateClientForAsync("salesmgr");

        var parameters = await finance.GetFromJsonAsync<List<Parameter>>("/api/v1/profit/parameters", ct);
        parameters!.Count.ShouldBe(16); // ومنها الهيكل الإداري مفصلاً (مشرف، مدير، دعم منطقة) وعمولة إدارة حساب الشريك
        var fuel = parameters.Single(p => p.Key == "fuel.price");
        fuel.Current.ShouldNotBeNull();

        var tomorrow = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3)).AddDays(1);

        // BR-14: لا سريان بأثر رجعي
        (await finance.PostAsJsonAsync("/api/v1/profit/parameters/fuel.price", new { value = 1_350, effectiveFrom = tomorrow.AddDays(-5) }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        // BR-13: مدير المبيعات يقرأ ولا يضبط
        (await manager.PostAsJsonAsync("/api/v1/profit/parameters/fuel.price", new { value = 1_350, effectiveFrom = tomorrow }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await finance.PostAsJsonAsync("/api/v1/profit/parameters/rep.commission_percent", new { value = 150, effectiveFrom = tomorrow }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await finance.PostAsJsonAsync("/api/v1/profit/parameters/structure.supervision_monthly", new { value = 170_000, effectiveFrom = tomorrow, note = "إعادة توزيع الإشراف" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        // نسخة ثانية في اليوم نفسه تعني تعديل نسخة قائمة: مرفوض
        (await finance.PostAsJsonAsync("/api/v1/profit/parameters/structure.supervision_monthly", new { value = 175_000, effectiveFrom = tomorrow }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var after = (await finance.GetFromJsonAsync<List<Parameter>>("/api/v1/profit/parameters", ct))!.Single(p => p.Key == "structure.supervision_monthly");
        after.Upcoming!.Value.ShouldBe(170_000);
        after.Current!.EffectiveTo.ShouldBe(tomorrow.AddDays(-1)); // النسخة السارية تُغلق اليوم ولا تُعدَّل قيمتها
        after.Current.Value.ShouldBe(90_000); // حصة المشرف المباشر وحده بعد فصل المدير ودعم المنطقة
    }

    [Fact]
    public async Task Sale_IsCostedInBackground_LossAlerted_AndEstimateReplacedOnTripClose()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep3");
        var finance = await factory.CreateClientForAsync("finance");

        var day = await rep.GetFromJsonAsync<Day>("/api/v1/field/me/day", ct);
        var customer = day!.Customers.First(c => c.Latitude.HasValue);
        var at = new { latitude = customer.Latitude!.Value, longitude = customer.Longitude!.Value, accuracyMeters = 8.0, isMocked = false };
        (await rep.PostAsJsonAsync("/api/v1/field/me/trip/start", new { position = at }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var visit = await rep.PostAsJsonAsync("/api/v1/field/me/visits", new { customerId = customer.Id, position = at }, ct);
        var visitId = await visit.Content.ReadFromJsonAsync<Guid>(ct);

        // بيع وحدة واحدة من أرخص صنف: مجمل ربحها لا يغطي تكلفة الزيارة ← فاتورة خاسرة
        var catalog = await rep.GetFromJsonAsync<Catalog>($"/api/v1/sales/sell-catalog/{customer.Id}", ct);
        var item = catalog!.Items.Where(i => i.VanQuantity >= 1).OrderBy(i => i.Price).First();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/sales/invoices")
        {
            Content = JsonContent.Create(new { customerId = customer.Id, paymentType = "Cash", lines = new[] { new { productId = item.ProductId, quantity = 1, discountPercent = 0 } } }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var created = await (await rep.SendAsync(request, ct)).Content.ReadFromJsonAsync<Created>(ct);
        created!.Status.ShouldBe("Posted");

        // FR-24: القيود تُحتسب من حدث الترحيل في الخلفية (الـ Outbox) خلال ثوانٍ
        var detail = await WaitForAsync(finance, $"/api/v1/profit/operations/{created.Id}", (Detail d) => true, ct);
        detail.Statement.NetSales.ShouldBeGreaterThan(0);
        detail.Estimated.ShouldBeTrue();
        detail.Entries.ShouldContain(e => e.Component == "Cogs" && e.Basis!.Contains("BR-15"));
        detail.Entries.ShouldContain(e => e.Component == "FieldEstimate" && e.Parameters.Count > 0); // BR-16: نسخ المعاملات مع كل قيد
        detail.Parameters.ShouldNotBeEmpty();

        // BR-18: الإنذار يُحفظ بأسبابه ويُشعَر به المدير المالي لحظتها
        detail.Statement.NetProfit.ShouldBeLessThan(0);
        detail.Alert.ShouldNotBeNull();
        detail.Alert.Reasons.ShouldNotBeNullOrWhiteSpace();
        await WaitForAsync(finance, "/api/v1/notify/alerts", (Feed f) => f.Items.Any(n => n.Kind == "profit.loss" && n.Title.Contains(detail.Number)), ct);

        var alerts = await finance.GetFromJsonAsync<Alerts>("/api/v1/profit/alerts", ct);
        alerts!.Items.ShouldContain(a => a.InvoiceId == created.Id);
        (await finance.PostAsync($"/api/v1/profit/alerts/{detail.Alert.Id}/ack", null, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await finance.GetFromJsonAsync<Alerts>("/api/v1/profit/alerts", ct))!.Items.ShouldNotContain(a => a.InvoiceId == created.Id);

        // إقفال اليوم: التكلفة الفعلية (حصة اليوم الثابتة ووقت الزيارة) تحل محل التقدير على الفاتورة نفسها
        (await rep.PostAsJsonAsync($"/api/v1/field/me/visits/{visitId}/checkout", new { outcome = "Sale" }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var preview = await rep.GetFromJsonAsync<ClosingPreview>("/api/v1/field/me/closing", ct);
        var closing = await rep.PostAsJsonAsync("/api/v1/field/me/closing", new { actualCash = preview!.ExpectedCash }, ct);
        (await closing.Content.ReadFromJsonAsync<ClosingResult>(ct))!.Status.ShouldBe("Closed");

        var actual = await WaitForAsync(finance, $"/api/v1/profit/operations/{created.Id}", (Detail d) => !d.Estimated, ct);
        actual.Statement.FieldEstimate.ShouldBe(0);
        actual.Statement.FixedCost.ShouldBeLessThan(0);
        actual.Entries.ShouldContain(e => e.Component == "FieldEstimate" && e.Basis!.Contains("عكس التقدير"));
        actual.Statement.GrossSales.ShouldBe(detail.Statement.GrossSales); // الإيراد لا يتغير؛ تتغير التكاليف فقط
    }

    [Fact]
    public async Task Reports_FollowDataScope_AndRankByNetProfit()
    {
        var ct = TestContext.Current.CancellationToken;
        var finance = await factory.CreateClientForAsync("finance");
        var supervisor = await factory.CreateClientForAsync("sup1");
        var rep = await factory.CreateClientForAsync("rep1");

        // التاريخ المزروع محتسب بالمحرك نفسه عند التشغيل
        var overview = await finance.GetFromJsonAsync<Overview>("/api/v1/profit/overview", ct);
        overview!.Invoices.ShouldBeGreaterThan(0);
        overview.Statement.GrossProfit.ShouldBeLessThan(overview.Statement.NetSales);
        overview.Trend.Count.ShouldBe(30);

        var all = await finance.GetFromJsonAsync<Ranking>("/api/v1/profit/ranking?dimension=Rep", ct);
        // المناديب الأربعة (وقد تضيف اختبارات أخرى مناديبها)، وعمليات قناة الموزعين والوكلاء صفاً صريحاً كي يطابق المجموع
        new[] { "أحمد الشامي", "خالد العنسي", "سالم الحداد", "ياسر المقطري" }.ShouldBeSubsetOf(all!.Rows.Select(r => r.Name));
        all.Rows.Count(r => r.Name == "قناة الموزعين والوكلاء").ShouldBe(1);
        all.Rows.Select(r => r.Statement.NetProfit).ShouldBeInOrder(SortDirection.Descending);

        // المشرف يرى فريقه فقط، والمندوب لا يرى تقارير الربحية
        var team = await supervisor.GetFromJsonAsync<Ranking>("/api/v1/profit/ranking?dimension=Rep", ct);
        team!.Rows.Count.ShouldBe(2);
        (await rep.GetAsync("/api/v1/profit/overview", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // دقة الأرقام: كل تقسيم (فريق، منطقة، مندوب، عميل، صنف، فئة، فرع) يُطابق إجمالي الشركة حتى آخر فلس —
        // لا قيد يضيع ولا يُحتسب مرتين، والتكاليف غير القابلة للتوزيع تظهر صفاً صريحاً لا تختفي
        // (الإجمالي من الاستجابة نفسها: اختبارات أخرى ترحّل عمليات بالتوازي، فإجمالي طلب سابق قد يسبق قيوداً جديدة)
        foreach (var dimension in new[] { "Rep", "Customer", "Product", "Category", "Territory", "Team", "Branch", "Center", "Channel" })
        {
            var ranking = (await finance.GetFromJsonAsync<Ranking>($"/api/v1/profit/ranking?dimension={dimension}", ct))!;
            var rows = ranking.Rows;
            var total = ranking.Total;
            rows.ShouldNotBeEmpty();
            rows.Sum(r => r.Statement.NetSales).ShouldBe(total.NetSales, $"{dimension}: صافي المبيعات");
            rows.Sum(r => r.Statement.GrossProfit).ShouldBe(total.GrossProfit, $"{dimension}: مجمل الربح");
            rows.Sum(r => r.Statement.NetProfit).ShouldBe(total.NetProfit, $"{dimension}: صافي الربح");
        }
    }

    private static async Task<T> WaitForAsync<T>(HttpClient client, string url, Func<T, bool> ready, CancellationToken ct)
    {
        for (var i = 0; i < 60; i++)
        {
            var response = await client.GetAsync(url, ct);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                var value = (await response.Content.ReadFromJsonAsync<T>(ct))!;
                if (ready(value))
                {
                    return value;
                }
            }

            await Task.Delay(500, ct);
        }

        throw new TimeoutException($"لم تجهز النتيجة خلال 30 ثانية: {url}");
    }
}
