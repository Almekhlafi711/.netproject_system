using System.Net;
using System.Net.Http.Json;
using SmartRep.IntegrationTests.Infrastructure;
using static SmartRep.IntegrationTests.Infrastructure.SalesTestKit;

namespace SmartRep.IntegrationTests;

/// <summary>
/// F7.3 + F7.4 على SQL Server: الفاتورة المعلّقة تحجز كمياتها (D7.2) وتدخل تعرّض العميل الائتماني، وفاتورتان آجلتان
/// متزامنتان لا تتجاوزان الحد معاً (قفل لكل عميل)، والاعتماد يعيد فحص المخزون والائتمان وحالة العميل قبل الترحيل.
/// التداخل مضبوط ببوابة على القفل نفسه الذي يأخذه الخادم، والفحص على المستندات والأرصدة في القاعدة لا على رمز الاستجابة.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class CreditAndReservationTests(SmartRepApiFactory factory)
{
    private sealed record Item(Guid ProductId, string Name, decimal Price, decimal MinPrice, decimal VanQuantity, decimal ReservedQuantity);

    private sealed record Catalog(List<Item> Items, decimal RepMaxDiscount);

    private sealed record Quote(decimal Total);

    private sealed record Invoice(Guid Id, string? Number, string Status, string? Reasons);

    [Fact]
    public async Task APendingInvoice_ReservesItsQuantities_UntilItIsRejected()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep2");
        var supervisor = await factory.CreateClientForAsync("sup1");
        var van = await VanAsync("rep2", ct);

        await InVisitAsync(rep, async (customer, _) =>
        {
            var catalog = await CatalogAsync(rep, customer, ct);
            var discount = catalog.RepMaxDiscount + 2;
            var item = catalog.Items.Where(i => i.VanQuantity >= 2 && i.Price * (1 - (discount / 100)) >= i.MinPrice).MinBy(i => i.VanQuantity);
            item.ShouldNotBeNull("يلزم صنف في السيارة يقبل خصماً فوق صلاحية المندوب");
            var before = await QuantityAsync(van, item.ProductId, ct);

            // فاتورة بكل المتاح وبخصم فوق الصلاحية: تنتظر الاعتماد، لا تمس الرصيد، وتحجز كمياتها
            var pending = await SellAsync(rep, customer, item.ProductId, item.VanQuantity, "Cash", discount, ct);
            pending.Status.ShouldBe("PendingApproval");
            (await QuantityAsync(van, item.ProductId, ct)).ShouldBe(before);
            var reserved = (await CatalogAsync(rep, customer, ct)).Items.Single(i => i.ProductId == item.ProductId);
            reserved.VanQuantity.ShouldBe(0);
            reserved.ReservedQuantity.ShouldBe(item.VanQuantity);

            // المحجوز لا يُباع: ولا وحدة، والرسالة بالمتاح بعد الحجز
            var refused = await PostKeyedAsync(rep, "/api/v1/sales/invoices", Sale(Guid.NewGuid(), customer, item.ProductId, 1), ct);
            refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            (await refused.Content.ReadAsStringAsync(ct)).ShouldContain("BR-05.InsufficientVanStock");

            // الرفض يفك الحجز فيُباع الصنف
            await ApprovalExecution.OpenedAsync(supervisor, pending.Id, ct);
            (await supervisor.PostAsJsonAsync($"/api/v1/sales/invoices/{pending.Id}/reject", new { reason = "الخصم غير مبرر" }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await ApprovalExecution.WaitAsync(supervisor, pending.Id, ct)).Execution.ShouldBe("Executed");
            (await CatalogAsync(rep, customer, ct)).Items.Single(i => i.ProductId == item.ProductId).VanQuantity.ShouldBe(item.VanQuantity);
            (await SellAsync(rep, customer, item.ProductId, 1, "Cash", 0, ct)).Status.ShouldBe("Posted");

            (await QuantityAsync(van, item.ProductId, ct)).ShouldBe(before - 1);
            await ShouldMatchMovementsAsync(van, item.ProductId, ct);
        }, ct);
    }

    [Fact]
    public async Task TwoConcurrentCreditInvoices_DoNotExceedTheLimitTogether()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep3");

        await InVisitAsync(rep, async (customer, _) =>
        {
            var item = await OneUnitAsync(rep, customer, 2, ct);
            var total = await TotalAsync(rep, customer, item.ProductId, "Credit", 0, ct);
            var exposure = await ExposureAsync(customer, ct);

            // الحد يتسع لفاتورة واحدة لا لاثنتين
            await using var limit = await LimitAsync(customer, exposure + (total * 1.5m), ct);
            await using var gate = await Gate.OnAppLockAsync(CreditLock(customer), ct);
            var first = PostKeyedAsync(rep, "/api/v1/sales/invoices", Sale(Guid.NewGuid(), customer, item.ProductId, 1, "Credit"), ct);
            var second = PostKeyedAsync(rep, "/api/v1/sales/invoices", Sale(Guid.NewGuid(), customer, item.ProductId, 1, "Credit"), ct);
            var bothWaited = await gate.WaitForAsync(2, ct, first, second);
            await gate.ReleaseAsync();

            var results = new[] { await ReadAsync(await first, ct), await ReadAsync(await second, ct) };
            results.Select(r => r.Status).Order().ShouldBe(["PendingApproval", "Posted"]);
            results.Single(r => r.Status == "PendingApproval").Reasons.ShouldNotBeNull().ShouldContain("CreditLimit");
            (await PostedCreditAsync(customer, ct)).ShouldBeLessThanOrEqualTo(exposure + (total * 1.5m));
            bothWaited.ShouldBeTrue("الطلبان ينتظران قفل ائتمان العميل نفسه");

            await CancelAsync(rep, results.Single(r => r.Status == "PendingApproval").Id, ct);
        }, ct);
    }

    [Fact]
    public async Task ApprovingAPendingCreditInvoice_WhileAnotherIsCreated_NeverExceedsTheLimitWithoutApproval()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep2");
        var supervisor = await factory.CreateClientForAsync("sup1");

        await InVisitAsync(rep, async (customer, _) =>
        {
            var catalog = await CatalogAsync(rep, customer, ct);
            var discount = catalog.RepMaxDiscount + 2;
            var item = catalog.Items.Where(i => i.VanQuantity >= 3 && i.Price * (1 - (discount / 100)) >= i.MinPrice).MinBy(i => i.VanQuantity);
            item.ShouldNotBeNull();
            var discounted = await TotalAsync(rep, customer, item.ProductId, "Credit", discount, ct);
            var plain = await TotalAsync(rep, customer, item.ProductId, "Credit", 0, ct);
            var exposure = await ExposureAsync(customer, ct);
            var cap = exposure + discounted + (plain / 2);
            await using var limit = await LimitAsync(customer, cap, ct);

            // A: آجلة ضمن الحد بخصم فوق الصلاحية، تنتظر الاعتماد للخصم وحده
            var a = await SellAsync(rep, customer, item.ProductId, 1, "Credit", discount, ct);
            a.Status.ShouldBe("PendingApproval");
            a.Reasons.ShouldBe("Discount");
            await ApprovalExecution.OpenedAsync(supervisor, a.Id, ct);

            // اعتماد A وإنشاء B معاً خلف قفل ائتمان العميل
            await using var gate = await Gate.OnAppLockAsync(CreditLock(customer), ct);
            var approve = supervisor.PostAsJsonAsync($"/api/v1/sales/invoices/{a.Id}/approve", new { note = (string?)null }, ct);
            (await approve).StatusCode.ShouldBe(HttpStatusCode.OK);
            var b = PostKeyedAsync(rep, "/api/v1/sales/invoices", Sale(Guid.NewGuid(), customer, item.ProductId, 1, "Credit"), ct);
            var waited = await gate.WaitForAsync(2, ct, b);
            await gate.ReleaseAsync();

            // أياً كان الأسبق: A تُرحَّل، وB تنتظر الاعتماد لتجاوز الحد، والمرحّل لا يتجاوز الحد
            var created = await ReadAsync(await b, ct);
            (await ApprovalExecution.WaitAsync(supervisor, a.Id, ct)).Execution.ShouldBe("Executed");
            (await StatusAsync(a.Id, ct)).ShouldBe("Posted");
            created.Status.ShouldBe("PendingApproval");
            created.Reasons.ShouldNotBeNull().ShouldContain("CreditLimit");
            (await PostedCreditAsync(customer, ct)).ShouldBeLessThanOrEqualTo(cap);
            waited.ShouldBeTrue("التنفيذ والإنشاء ينتظران قفل ائتمان العميل نفسه");

            await CancelAsync(rep, created.Id, ct);
        }, ct);
    }

    [Fact]
    public async Task Approval_RechecksCreditAndCustomer_AndFailsExecutionWithoutAnyEffect()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep2");
        var supervisor = await factory.CreateClientForAsync("sup1");
        var van = await VanAsync("rep2", ct);

        await InVisitAsync(rep, async (customer, _) =>
        {
            var catalog = await CatalogAsync(rep, customer, ct);
            var discount = catalog.RepMaxDiscount + 2;
            var item = catalog.Items.Where(i => i.VanQuantity >= 3 && i.Price * (1 - (discount / 100)) >= i.MinPrice).MinBy(i => i.VanQuantity);
            item.ShouldNotBeNull();
            var before = await QuantityAsync(van, item.ProductId, ct);
            var exposure = await ExposureAsync(customer, ct);
            var posted = await PostedCreditAsync(customer, ct);

            // 1) الحد خُفّض بعد الطلب (مزامنة الـ ERP): الاعتماد كان للخصم لا لتجاوز الحد ← يتعذر التنفيذ بسببه.
            // الحد يتسع للفاتورة لحظة البيع، فسببها الخصم وحده (عميل البيانات التجريبية قد يكون فوق حده أصلاً)
            await using var roomy = await LimitAsync(customer, exposure + (await TotalAsync(rep, customer, item.ProductId, "Credit", discount, ct) * 10), ct);
            var credit = await SellAsync(rep, customer, item.ProductId, 1, "Credit", discount, ct);
            credit.Reasons.ShouldBe("Discount");
            credit.Status.ShouldBe("PendingApproval");
            await ApprovalExecution.OpenedAsync(supervisor, credit.Id, ct);
            await using (await LimitAsync(customer, exposure, ct))
            {
                (await supervisor.PostAsJsonAsync($"/api/v1/sales/invoices/{credit.Id}/approve", new { note = (string?)null }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
                var failed = await ApprovalExecution.WaitAsync(supervisor, credit.Id, ct);
                failed.Execution.ShouldBe("Failed");
                failed.ExecutionError.ShouldNotBeNull().ShouldContain("الحد الائتماني");
            }

            // 2) العميل أُوقف بعد الطلب ← يتعذر تنفيذ اعتماد فاتورته النقدية
            var cash = await SellAsync(rep, customer, item.ProductId, 1, "Cash", discount, ct);
            cash.Status.ShouldBe("PendingApproval");
            await ApprovalExecution.OpenedAsync(supervisor, cash.Id, ct);
            await ExecuteAsync("UPDATE crm.Customers SET Status = N'Suspended' WHERE Id = @c", ct, ("c", customer));
            try
            {
                (await supervisor.PostAsJsonAsync($"/api/v1/sales/invoices/{cash.Id}/approve", new { note = (string?)null }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
                var failed = await ApprovalExecution.WaitAsync(supervisor, cash.Id, ct);
                failed.Execution.ShouldBe("Failed");
                failed.ExecutionError.ShouldNotBeNull().ShouldContain("موقوف");
            }
            finally
            {
                await ExecuteAsync("UPDATE crm.Customers SET Status = N'Active' WHERE Id = @c", ct, ("c", customer));
            }

            // لا أثر: الفاتورتان معلّقتان بلا رقم، والمخزون والذمة والسندات كما هي
            foreach (var id in new[] { credit.Id, cash.Id })
            {
                (await StatusAsync(id, ct)).ShouldBe("PendingApproval");
                (await ScalarAsync<int>("SELECT COUNT(*) FROM sales.Invoices WHERE Id = @i AND Number IS NULL", ct, ("i", id))).ShouldBe(1);
                (await ScalarAsync<int>("SELECT COUNT(*) FROM sales.ReceiptAllocations WHERE InvoiceId = @i", ct, ("i", id))).ShouldBe(0);
            }

            (await QuantityAsync(van, item.ProductId, ct)).ShouldBe(before);
            (await PostedCreditAsync(customer, ct)).ShouldBe(posted);
            await ShouldMatchMovementsAsync(van, item.ProductId, ct);

            await CancelAsync(rep, credit.Id, ct);
            await CancelAsync(rep, cash.Id, ct);
        }, ct);
    }

    /// <summary>اسم قفل ائتمان العميل كما يأخذه الخادم.</summary>
    private static string CreditLock(Guid customerId) => $"sales.credit:{customerId:N}";

    private static async Task<Catalog> CatalogAsync(HttpClient rep, Guid customer, CancellationToken ct) =>
        (await rep.GetFromJsonAsync<Catalog>($"/api/v1/sales/sell-catalog/{customer}", ct))!;

    private static async Task<Item> OneUnitAsync(HttpClient rep, Guid customer, decimal atLeast, CancellationToken ct) =>
        (await CatalogAsync(rep, customer, ct)).Items.Where(i => i.VanQuantity >= atLeast).MaxBy(i => i.VanQuantity)
        ?? throw new InvalidOperationException("لا صنف كافٍ في السيارة");

    private static async Task<decimal> TotalAsync(HttpClient rep, Guid customer, Guid product, string payment, decimal discount, CancellationToken ct)
    {
        var response = await rep.PostAsJsonAsync(
            "/api/v1/sales/quote", new { customerId = customer, paymentType = payment, lines = new[] { new { productId = product, quantity = 1, discountPercent = discount } } }, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<Quote>(ct))!.Total;
    }

    private static async Task<Invoice> SellAsync(HttpClient rep, Guid customer, Guid product, decimal quantity, string payment, decimal discount, CancellationToken ct) =>
        await ReadAsync(await PostKeyedAsync(rep, "/api/v1/sales/invoices", Sale(Guid.NewGuid(), customer, product, quantity, payment, discount), ct), ct);

    private static async Task<Invoice> ReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(ct));
        return (await response.Content.ReadFromJsonAsync<Invoice>(ct))!;
    }

    private static async Task CancelAsync(HttpClient rep, Guid invoice, CancellationToken ct) =>
        (await rep.PostAsync($"/api/v1/sales/invoices/{invoice}/cancel", null, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

    private static Task<string> StatusAsync(Guid invoice, CancellationToken ct) =>
        ScalarAsync<string>("SELECT Status FROM sales.Invoices WHERE Id = @i", ct, ("i", invoice));

    /// <summary>الذمة المرحّلة ناقص الأرصدة الدائنة، ومعها الآجل المعلّق: تعرّض العميل الائتماني.</summary>
    private static Task<decimal> ExposureAsync(Guid customer, CancellationToken ct) =>
        ScalarAsync<decimal>(
            """
            SELECT ISNULL((SELECT SUM(Balance) FROM sales.Invoices WHERE CustomerId = @c AND Status = N'Posted' AND Balance > 0), 0)
                 - ISNULL((SELECT SUM(Amount - AppliedToInvoice) FROM sales.CreditNotes WHERE CustomerId = @c), 0)
                 + ISNULL((SELECT SUM(Total) FROM sales.Invoices WHERE CustomerId = @c AND Status = N'PendingApproval' AND PaymentType = N'Credit'), 0)
            """, ct, ("c", customer));

    /// <summary>الذمة المرحّلة ناقص الأرصدة الدائنة.</summary>
    private static Task<decimal> PostedCreditAsync(Guid customer, CancellationToken ct) =>
        ScalarAsync<decimal>(
            """
            SELECT ISNULL((SELECT SUM(Balance) FROM sales.Invoices WHERE CustomerId = @c AND Status = N'Posted' AND Balance > 0), 0)
                 - ISNULL((SELECT SUM(Amount - AppliedToInvoice) FROM sales.CreditNotes WHERE CustomerId = @c), 0)
            """, ct, ("c", customer));

    /// <summary>يضبط حد العميل الائتماني (كما تفعل مزامنة الـ ERP) ويعيده عند الانتهاء.</summary>
    private static async Task<IAsyncDisposable> LimitAsync(Guid customer, decimal limit, CancellationToken ct)
    {
        var original = await ScalarAsync<decimal>("SELECT CreditLimit FROM crm.Customers WHERE Id = @c", ct, ("c", customer));
        await ExecuteAsync("UPDATE crm.Customers SET CreditLimit = @l WHERE Id = @c", ct, ("l", limit), ("c", customer));
        return new Restore(() => ExecuteAsync("UPDATE crm.Customers SET CreditLimit = @l WHERE Id = @c", CancellationToken.None, ("l", original), ("c", customer)));
    }

    private sealed class Restore(Func<Task> undo) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await undo();
    }
}
