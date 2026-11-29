using System.Net;
using System.Net.Http.Json;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// العملاء والمنتجات (الدورة S1): نطاق البيانات للمندوب، والتحويل دون حذف التاريخ (BR-04)،
/// والحد الأدنى للسعر (BR-05)، ودورة العميل المستهدف، والصلاحيات (BR-03).
/// تعتمد على البيانات التجريبية التي يزرعها الخادم في بيئة التطوير.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class CustomersTests(SmartRepApiFactory factory)
{
    private sealed record Page<T>(List<T> Items, int TotalCount);

    private sealed record CustomerItem(Guid Id, string Code, string Name, Guid? CurrentRepId, string? CurrentRepName);

    private sealed record Assignment(Guid RepId, string RepName, DateOnly ValidFrom, DateOnly? ValidTo, bool IsCurrent, string? DebtResponsibility);

    private sealed record CustomerDetail(Guid Id, string Code, Guid? CurrentRepId, List<Assignment> Assignments);

    private sealed record Rep(Guid RepId, string Name, int Customers);

    private sealed record Prospect(Guid Id, string Name, string Status, bool CanReview);

    private sealed record Product(Guid Id, string Code, decimal? DefaultPrice, decimal? MarginPercent);

    private sealed record PriceList(Guid Id, string Code, bool IsDefault, int LinesCount);

    private static async Task<List<Rep>> RepsAsync(HttpClient client, CancellationToken ct) =>
        (await client.GetFromJsonAsync<List<Rep>>("/api/v1/crm/assignments/reps", ct))!;

    [Fact]
    public async Task SalesRep_SeesOnlyOwnCustomers()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");
        var rep = await factory.CreateClientForAsync("rep3");

        var all = await manager.GetFromJsonAsync<Page<CustomerItem>>("/api/v1/crm/customers?pageSize=200", ct);
        var own = await rep.GetFromJsonAsync<Page<CustomerItem>>("/api/v1/crm/customers?pageSize=200", ct);

        own!.Items.ShouldNotBeEmpty();
        own.TotalCount.ShouldBeLessThan(all!.TotalCount);
        var repId = own.Items[0].CurrentRepId;
        own.Items.ShouldAllBe(c => c.CurrentRepId == repId);

        // عميل مندوب آخر: غير موجود بالنسبة له (لا 403 حتى لا يُكشف وجوده)
        var foreign = all.Items.First(c => c.CurrentRepId != null && c.CurrentRepId != repId);
        (await rep.GetAsync($"/api/v1/crm/customers/{foreign.Id}", ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Transfer_ClosesPreviousAssignment_AndMovesScope()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");
        var reps = await RepsAsync(manager, ct);
        var from = reps.First(r => r.Name == "سالم الحداد");
        var to = reps.First(r => r.Name == "ياسر المقطري");

        var list = await manager.GetFromJsonAsync<Page<CustomerItem>>($"/api/v1/crm/customers?pageSize=200&repId={from.RepId}", ct);
        var customer = list!.Items.First();

        var moved = await manager.PostAsJsonAsync("/api/v1/crm/assignments",
            new { customerIds = new[] { customer.Id }, repId = to.RepId, debtResponsibility = "NewRep", reason = "إعادة توزيع" }, ct);
        moved.StatusCode.ShouldBe(HttpStatusCode.OK);

        var detail = await manager.GetFromJsonAsync<CustomerDetail>($"/api/v1/crm/customers/{customer.Id}", ct);
        detail!.CurrentRepId.ShouldBe(to.RepId);

        // BR-04: السابق أُغلق ولم يُحذف، والحالي واحد فقط
        detail.Assignments.Count(a => a.IsCurrent).ShouldBe(1);
        var previous = detail.Assignments.First(a => a.RepId == from.RepId);
        previous.ValidTo.ShouldNotBeNull();
        detail.Assignments.First(a => a.IsCurrent).DebtResponsibility.ShouldBe("NewRep");

        // تكرار الإسناد لنفس المندوب مرفوض
        var again = await manager.PostAsJsonAsync("/api/v1/crm/assignments",
            new { customerIds = new[] { customer.Id }, repId = to.RepId, debtResponsibility = "PreviousRep" }, ct);
        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // النطاق يتبع الإسناد: المندوب السابق لم يعد يرى العميل
        var oldRep = await factory.CreateClientForAsync("rep3");
        (await oldRep.GetAsync($"/api/v1/crm/customers/{customer.Id}", ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var newRep = await factory.CreateClientForAsync("rep4");
        (await newRep.GetAsync($"/api/v1/crm/customers/{customer.Id}", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Prospect_SubmittedByRep_ApprovedBySupervisor_BecomesCustomer()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep1");
        var supervisor = await factory.CreateClientForAsync("sup1");

        var submitted = await rep.PostAsJsonAsync("/api/v1/crm/prospects",
            new { name = "بقالة الاختبار الآلي", segment = "Retail", phone = "777000111", latitude = 15.40m, longitude = 44.19m, estimatedMonthlyPurchases = 200000 }, ct);
        submitted.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = await submitted.Content.ReadFromJsonAsync<Guid>(ct);

        // المندوب لا يملك صلاحية المراجعة
        (await rep.PostAsJsonAsync($"/api/v1/crm/prospects/{id}/approve", new { creditLimit = 100000, paymentTermDays = 7, assignToSubmitter = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // المشرف يرى ما رفعه فريقه ويستطيع مراجعته
        var pending = await supervisor.GetFromJsonAsync<Page<Prospect>>("/api/v1/crm/prospects?status=Pending&pageSize=200", ct);
        pending!.Items.ShouldContain(p => p.Id == id && p.CanReview);

        var approved = await supervisor.PostAsJsonAsync($"/api/v1/crm/prospects/{id}/approve",
            new { creditLimit = 150000, paymentTermDays = 7, assignToSubmitter = true, note = "موقع ممتاز" }, ct);
        approved.StatusCode.ShouldBe(HttpStatusCode.OK);
        var customerId = await approved.Content.ReadFromJsonAsync<Guid>(ct);

        // أُسند للمندوب الذي استقطبه، فيراه في عملائه برمز متسلسل من الخادم
        var mine = await rep.GetFromJsonAsync<CustomerDetail>($"/api/v1/crm/customers/{customerId}", ct);
        mine!.Code.ShouldStartWith("C-");
        mine.Assignments.ShouldHaveSingleItem().IsCurrent.ShouldBeTrue();

        // لا يُراجَع مرتين
        (await supervisor.PostAsJsonAsync($"/api/v1/crm/prospects/{id}/reject", new { reason = "تكرار" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task PriceList_RejectsMinPriceAbovePrice_AndAdminHasNoCommercialAccess()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");
        var rep = await factory.CreateClientForAsync("rep1");
        var admin = await factory.CreateClientForAsync("itadmin");

        var created = await manager.PostAsJsonAsync("/api/v1/catalog/products",
            new { code = "TST-001", name = "صنف اختبار", category = "اختبار", unit = "كرتون", packSize = 12, standardCost = 1000, taxRate = 0 }, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var productId = await created.Content.ReadFromJsonAsync<Guid>(ct);

        var list = await manager.PostAsJsonAsync("/api/v1/catalog/price-lists",
            new { code = "TST", name = "قائمة اختبار", currency = "YER", validFrom = "2026-01-01", adjustPercent = 0 }, ct);
        list.StatusCode.ShouldBe(HttpStatusCode.Created);
        var listId = await list.Content.ReadFromJsonAsync<Guid>(ct);

        // BR-05: الحد الأدنى أعلى من السعر مرفوض بسبب واضح
        var invalid = await manager.PutAsJsonAsync($"/api/v1/catalog/price-lists/{listId}/prices",
            new { prices = new[] { new { productId, price = 1200, minPrice = 1300 } } }, ct);
        invalid.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        (await manager.PutAsJsonAsync($"/api/v1/catalog/price-lists/{listId}/prices",
            new { prices = new[] { new { productId, price = 1250, minPrice = 1150 } } }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // نسخ القائمة مع رفع 10%
        var copy = await manager.PostAsJsonAsync("/api/v1/catalog/price-lists",
            new { code = "TST2", name = "نسخة +10%", currency = "YER", validFrom = "2026-01-01", copyFromId = listId, adjustPercent = 10 }, ct);
        copy.StatusCode.ShouldBe(HttpStatusCode.Created);
        var lists = await manager.GetFromJsonAsync<List<PriceList>>("/api/v1/catalog/price-lists", ct);
        lists!.First(l => l.Code == "TST2").LinesCount.ShouldBe(1);

        // المندوب يقرأ الأصناف ولا يعدّلها؛ ومسؤول التقنية لا يرى بيانات تجارية أصلاً (BR-03)
        (await rep.GetAsync("/api/v1/catalog/products", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await rep.PutAsJsonAsync($"/api/v1/catalog/products/{productId}/active", new { active = false }, ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.GetAsync("/api/v1/catalog/products", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.GetAsync("/api/v1/crm/customers", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
