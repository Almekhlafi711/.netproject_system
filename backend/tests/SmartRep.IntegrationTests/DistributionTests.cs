using System.Net;
using System.Net.Http.Json;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// قناة الموزعين والوكلاء (الدورة S8): طلبية الشريك تُسعَّر من القائمة وتُصرف من المستودع وتُحمَّل على ربحيته
/// بسلسلة الجدول 3-5 (FR-15، FR-26)؛ وتجاوز الائتمان يذهب للاعتماد ولا يُرحَّل إلا بقراره (BR-06)؛ والتحصيل
/// يصحّح تكلفة الائتمان بمدة الدين الفعلية (FR-24)؛ وترتيب مراكز الربحية والقنوات يطابق إجمالي الشركة (FR-27).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class DistributionTests(SmartRepApiFactory factory)
{
    private sealed record Territory(Guid Id, string Code, bool IsActive);

    private sealed record Territories(List<Territory> Items);

    private sealed record CatalogItem(Guid ProductId, string Name, decimal Price, decimal Available);

    private sealed record Catalog(decimal TradeDiscountPercent, decimal AvailableCredit, List<CatalogItem> Items);

    private sealed record OrderResult(Guid Id, string? Number, string Status, decimal Total);

    private sealed record OrderDetail(Guid Id, string? Number, string Status, decimal Gross, decimal TradeDiscount, decimal Net, decimal Total, decimal Paid, decimal Balance, decimal? ExpectedNetProfit = null);

    private sealed record PreviewProfit(decimal NetSales, decimal Cogs, decimal GrossProfit, decimal NetProfit, bool Loss);

    private sealed record Preview(PreviewProfit Profit, bool NeedsApproval, List<string> Reasons);

    private sealed record Card(Guid Id, string Type, Guid SourceId, bool CanDecide);

    private sealed record Decision(string Status, bool Final);

    private sealed record Statement(decimal GrossSales, decimal TradeDiscount, decimal NetSales, decimal GrossProfit, decimal CreditCost, decimal Transport, decimal NetProfit);

    private sealed record Entry(string Component, decimal Amount);

    private sealed record ProfitDetail(string Source, string Channel, string? PartnerName, Statement Statement, List<Entry> Entries);

    private sealed record RankRow(Guid? Id, string Name, string? Kind, Statement Statement, int SalesRank, int ProfitRank);

    private sealed record Ranking(Statement Total, List<RankRow> Rows);

    private sealed record Overview(Statement Statement);

    private sealed record OpRow(Guid SourceId, string Source, string Channel, decimal NetProfit);

    private sealed record Page(List<OpRow> Items, int TotalCount);

    /// <summary>شريك جديد بشروط محددة يجعل الاختبار مستقلاً عن التاريخ المزروع.</summary>
    private static async Task<Guid> CreatePartnerAsync(HttpClient manager, string name, string kind, decimal discount, decimal creditLimit, CancellationToken ct)
    {
        var territories = (await manager.GetFromJsonAsync<Territories>("/api/v1/org/territories", ct))!.Items;
        var response = await manager.PostAsJsonAsync("/api/v1/crm/partners", new
        {
            branchId = (Guid?)null,
            partner = new
            {
                name, kind, territoryId = territories.First(t => t.IsActive).Id, contactPerson = "اختبار", phone = "770000000", city = "صنعاء", address = (string?)null,
                tradeDiscountPercent = discount, paymentTermDays = 30, creditLimit, contractStart = DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(-1),
                contractEnd = (DateOnly?)null, notes = (string?)null, tiers = new[] { new { minQuantity = 1, bonusPercent = 1 } },
            },
        }, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await response.Content.ReadFromJsonAsync<Guid>(ct);
    }

    private static HttpRequestMessage Keyed(HttpMethod method, string url, object body) =>
        new(method, url) { Content = JsonContent.Create(body), Headers = { { "Idempotency-Key", Guid.NewGuid().ToString() } } };

    [Fact]
    public async Task UnprofitableOrder_IsHeldBeforeSupply_WithItsExpectedLossAndReason()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");

        // خصم تجاري 30% يتجاوز هامش أي صنف: الطلبية ستُرحَّل خاسرة حتماً
        var partnerId = await CreatePartnerAsync(manager, $"موزع خاسر {Guid.NewGuid():N}"[..20], "Distributor", 30, 100_000_000, ct);
        var catalog = (await manager.GetFromJsonAsync<Catalog>($"/api/v1/distribution/catalog/{partnerId}", ct))!;
        var item = catalog.Items.First(i => i.Available >= 10);
        var lines = new[] { new { productId = item.ProductId, quantity = 10 } };

        var preview = (await (await manager.PostAsJsonAsync("/api/v1/distribution/orders/preview", new { partnerId, lines }, ct)).Content.ReadFromJsonAsync<Preview>(ct))!;
        preview.Profit.Loss.ShouldBeTrue();
        preview.Profit.NetProfit.ShouldBeLessThan(0);
        preview.Profit.GrossProfit.ShouldBe(preview.Profit.NetSales - preview.Profit.Cogs);
        preview.NeedsApproval.ShouldBeTrue();
        preview.Reasons.ShouldContain(r => r.Contains("غير مربحة"));

        // الإدخال: بلا رقم ولا صرف، وصافي ربحها المتوقع محفوظ عليها، والطلب في مركز الاعتمادات بسببه
        var created = await (await manager.SendAsync(Keyed(HttpMethod.Post, "/api/v1/distribution/orders", new { partnerId, lines }), ct)).Content.ReadFromJsonAsync<OrderResult>(ct);
        created!.Status.ShouldBe("PendingApproval");
        created.Number.ShouldBeNull();
        var after = (await manager.GetFromJsonAsync<Catalog>($"/api/v1/distribution/catalog/{partnerId}", ct))!;
        after.Items.Single(i => i.ProductId == item.ProductId).Available.ShouldBe(item.Available);

        var order = (await manager.GetFromJsonAsync<OrderDetail>($"/api/v1/distribution/orders/{created.Id}", ct))!;
        order.ExpectedNetProfit.ShouldBe(preview.Profit.NetProfit);
    }

    [Fact]
    public async Task PartnerOrder_PostsStockIssue_AndChargesTheChannelCostChain()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");
        var partnerId = await CreatePartnerAsync(manager, $"موزع اختبار {Guid.NewGuid():N}"[..20], "Distributor", 8, 100_000_000, ct);

        var catalog = (await manager.GetFromJsonAsync<Catalog>($"/api/v1/distribution/catalog/{partnerId}", ct))!;
        catalog.TradeDiscountPercent.ShouldBe(8);

        // صنف تبقى طلبيته رابحة بعد تكاليف القناة (معاينة الربحية نفسها التي تقرر الإيقاف)؛ الخاسرة تُوقف — اختبار مستقل
        CatalogItem? item = null;
        foreach (var candidate in catalog.Items.Where(i => i.Available >= 10))
        {
            var preview = await (await manager.PostAsJsonAsync("/api/v1/distribution/orders/preview",
                new { partnerId, lines = new[] { new { productId = candidate.ProductId, quantity = 10 } } }, ct)).Content.ReadFromJsonAsync<Preview>(ct);
            if (preview is { Profit.Loss: false, NeedsApproval: false })
            {
                item = candidate;
                break;
            }
        }

        item.ShouldNotBeNull("يلزم صنف واحد على الأقل تربح طلبيته بخصم 8%");

        var request = Keyed(HttpMethod.Post, "/api/v1/distribution/orders", new { partnerId, lines = new[] { new { productId = item.ProductId, quantity = 10 } } });
        var created = await (await manager.SendAsync(request, ct)).Content.ReadFromJsonAsync<OrderResult>(ct);
        created!.Status.ShouldBe("Posted");
        created.Number.ShouldNotBeNull().ShouldStartWith("PO-");

        // الصرف من المستودع (BR-09: الرصيد ناتج الحركة)
        var after = (await manager.GetFromJsonAsync<Catalog>($"/api/v1/distribution/catalog/{partnerId}", ct))!;
        after.Items.Single(i => i.ProductId == item.ProductId).Available.ShouldBe(item.Available - 10);

        var order = (await manager.GetFromJsonAsync<OrderDetail>($"/api/v1/distribution/orders/{created.Id}", ct))!;
        order.Gross.ShouldBe(item.Price * 10);
        order.TradeDiscount.ShouldBe(Math.Round(order.Gross * 0.08m, 0));
        order.Net.ShouldBe(order.Gross - order.TradeDiscount);

        // محرك الربحية يحمّل الطلبية في الخلفية من حدث الترحيل: الشريك مركز الربحية لا مندوب
        var profit = await WaitForAsync<ProfitDetail>(manager, $"/api/v1/profit/operations/{created.Id}", _ => true, ct);
        profit.Source.ShouldBe("PartnerOrder");
        profit.Channel.ShouldBe("Distributor");
        profit.Statement.GrossSales.ShouldBe(order.Gross);
        profit.Statement.TradeDiscount.ShouldBe(-order.TradeDiscount);
        profit.Statement.NetSales.ShouldBe(order.Net);
        profit.Statement.CreditCost.ShouldBeLessThan(0); // أجل 30 يوماً
        profit.Entries.ShouldContain(e => e.Component == "Incentive"); // بلغ أول شريحة (وحدة واحدة)

        // شحنة الطلبية تُحمَّل عليها
        var shipment = Keyed(HttpMethod.Post, "/api/v1/distribution/shipments", new { orderIds = new[] { created.Id }, carrier = "ناقل الاختبار", cost = 5_000 });
        (await manager.SendAsync(shipment, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var shipped = await WaitForAsync<ProfitDetail>(manager, $"/api/v1/profit/operations/{created.Id}", p => p.Statement.Transport != 0, ct);
        shipped.Statement.Transport.ShouldBe(-5_000);
    }

    [Fact]
    public async Task PartnerOrder_OverCredit_WaitsForApproval_AndPostsOnlyOnDecision()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");
        var gm = await factory.CreateClientForAsync("gm");
        var partnerId = await CreatePartnerAsync(manager, $"وكيل ائتمان {Guid.NewGuid():N}"[..20], "Agent", 5, 1_000, ct);
        var catalog = (await manager.GetFromJsonAsync<Catalog>($"/api/v1/distribution/catalog/{partnerId}", ct))!;
        var item = catalog.Items.First(i => i.Available >= 5);

        var request = Keyed(HttpMethod.Post, "/api/v1/distribution/orders", new { partnerId, lines = new[] { new { productId = item.ProductId, quantity = 5 } } });
        var created = await (await manager.SendAsync(request, ct)).Content.ReadFromJsonAsync<OrderResult>(ct);
        created!.Status.ShouldBe("PendingApproval");
        created.Number.ShouldBeNull(); // لا رقم ولا صرف قبل القرار (FR-09، BR-06)
        var untouched = (await manager.GetFromJsonAsync<Catalog>($"/api/v1/distribution/catalog/{partnerId}", ct))!;
        untouched.Items.Single(i => i.ProductId == item.ProductId).Available.ShouldBe(item.Available);

        // من سجّلها لا يعتمدها (BR-02)، والمدير العام يعتمد فتُرحَّل وتُصرف (بعد أن يُفتح طلبها من حدث حفظها، F2.2b)
        await ApprovalExecution.OpenedAsync(manager, created.Id, ct);
        var mine = await manager.GetFromJsonAsync<List<Card>>("/api/v1/gov/approvals?box=Pending", ct);
        mine!.Single(c => c.SourceId == created.Id).CanDecide.ShouldBeFalse();
        var card = (await gm.GetFromJsonAsync<List<Card>>("/api/v1/gov/approvals?box=Mine", ct))!.Single(c => c.SourceId == created.Id);
        card.Type.ShouldBe("PartnerOrder");
        var decision = await (await gm.PostAsJsonAsync($"/api/v1/gov/approvals/{card.Id}/decide", new { decision = "Approve", note = "شريك جديد بضمان بنكي" }, ct))
            .Content.ReadFromJsonAsync<Decision>(ct);
        decision!.Final.ShouldBeTrue();
        (await ApprovalExecution.WaitAsync(gm, created.Id, ct)).Execution.ShouldBe("Executed"); // الأثر يلي القرار (F2.2)

        var order = (await manager.GetFromJsonAsync<OrderDetail>($"/api/v1/distribution/orders/{created.Id}", ct))!;
        order.Status.ShouldBe("Posted");
        order.Number.ShouldNotBeNull().ShouldStartWith("PO-");
        var after = (await manager.GetFromJsonAsync<Catalog>($"/api/v1/distribution/catalog/{partnerId}", ct))!;
        after.Items.Single(i => i.ProductId == item.ProductId).Available.ShouldBe(item.Available - 5);
        await WaitForAsync<ProfitDetail>(manager, $"/api/v1/profit/operations/{created.Id}", p => p.Channel == "Agent", ct);
    }

    [Fact]
    public async Task Collection_TrueUp_ChargesTheActualDebtDays()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");
        var partnerId = await CreatePartnerAsync(manager, $"موزع سداد {Guid.NewGuid():N}"[..20], "Distributor", 5, 100_000_000, ct);
        var catalog = (await manager.GetFromJsonAsync<Catalog>($"/api/v1/distribution/catalog/{partnerId}", ct))!;
        var item = catalog.Items.First(i => i.Available >= 4);
        var request = Keyed(HttpMethod.Post, "/api/v1/distribution/orders", new { partnerId, lines = new[] { new { productId = item.ProductId, quantity = 4 } } });
        var created = (await (await manager.SendAsync(request, ct)).Content.ReadFromJsonAsync<OrderResult>(ct))!;
        var before = await WaitForAsync<ProfitDetail>(manager, $"/api/v1/profit/operations/{created.Id}", _ => true, ct);

        // سداد كامل في اليوم نفسه بدل أجل 30 يوماً: يُستردّ تمويل الأيام التي لم يُحتج إليها (الفرق كامل التقدير)
        var receipt = Keyed(HttpMethod.Post, "/api/v1/distribution/receipts", new { partnerId, amount = created.Total, method = "Cash" });
        (await manager.SendAsync(receipt, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var paid = (await manager.GetFromJsonAsync<OrderDetail>($"/api/v1/distribution/orders/{created.Id}", ct))!;
        paid.Balance.ShouldBe(0);

        var after = await WaitForAsync<ProfitDetail>(manager, $"/api/v1/profit/operations/{created.Id}", p => p.Statement.CreditCost != before.Statement.CreditCost, ct);
        after.Statement.CreditCost.ShouldBe(0, 0.05m); // مدة الدين الفعلية صفر
    }

    [Fact]
    public async Task ProfitCenters_AndChannels_ReconcileWithTheCompanyTotal()
    {
        var ct = TestContext.Current.CancellationToken;
        var finance = await factory.CreateClientForAsync("finance");
        var supervisor = await factory.CreateClientForAsync("sup1");

        // نقطتان مختلفتان على البيانات نفسها: تُقرآن بعد أن تهدأ قيود الاختبارات السابقة في الخلفية، لا بينها
        await BackgroundWork.SettledAsync(ct);
        var total = (await finance.GetFromJsonAsync<Overview>("/api/v1/profit/overview", ct))!.Statement;
        foreach (var dimension in new[] { "Center", "Channel" })
        {
            var rows = (await finance.GetFromJsonAsync<Ranking>($"/api/v1/profit/ranking?dimension={dimension}", ct))!.Rows;
            rows.Sum(r => r.Statement.NetSales).ShouldBe(total.NetSales, $"{dimension}: صافي المبيعات");
            rows.Sum(r => r.Statement.NetProfit).ShouldBe(total.NetProfit, $"{dimension}: صافي الربح");
        }

        // القنوات الثلاث، والمراكز تجمع المناديب الأربعة مع الموزعين والوكلاء في ترتيب واحد (FR-27)
        var channels = (await finance.GetFromJsonAsync<Ranking>("/api/v1/profit/ranking?dimension=Channel", ct))!.Rows;
        channels.Select(c => c.Kind).ShouldBe(["Direct", "Distributor", "Agent"], ignoreOrder: true);
        var centers = (await finance.GetFromJsonAsync<Ranking>("/api/v1/profit/ranking?dimension=Center", ct))!.Rows;
        centers.Count(c => c.Kind == "Direct").ShouldBe(4);
        centers.Count(c => c.Kind is "Distributor" or "Agent").ShouldBeGreaterThanOrEqualTo(3);

        // بُعد الشركاء = قناة الشركاء وحدها؛ وفي بُعد المناديب تظهر صفاً صريحاً فلا تضيع من الإجمالي
        var partners = (await finance.GetFromJsonAsync<Ranking>("/api/v1/profit/ranking?dimension=Partner", ct))!;
        var channelPartner = (await finance.GetFromJsonAsync<Overview>("/api/v1/profit/overview?channel=Partner", ct))!.Statement;
        partners.Rows.Sum(r => r.Statement.NetProfit).ShouldBe(channelPartner.NetProfit);
        var reps = (await finance.GetFromJsonAsync<Ranking>("/api/v1/profit/ranking?dimension=Rep", ct))!.Rows;
        reps.ShouldContain(r => r.Id == null && r.Name == "قناة الموزعين والوكلاء");

        // نطاق المشرف: فريقه فقط، ولا قيد لقناة الشركاء
        var team = (await supervisor.GetFromJsonAsync<Ranking>("/api/v1/profit/ranking?dimension=Center", ct))!.Rows;
        team.Count.ShouldBe(2);
        team.ShouldAllBe(r => r.Kind == "Direct");
    }

    [Fact]
    public async Task Distribution_IsScoped_ByPermission()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep1");
        var finance = await factory.CreateClientForAsync("finance");
        (await rep.GetAsync("/api/v1/distribution/overview", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await finance.GetAsync("/api/v1/distribution/overview", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // المالي يقرأ ولا يسجّل
        var request = Keyed(HttpMethod.Post, "/api/v1/distribution/receipts", new { partnerId = Guid.NewGuid(), amount = 1, method = "Cash" });
        (await finance.SendAsync(request, ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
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
