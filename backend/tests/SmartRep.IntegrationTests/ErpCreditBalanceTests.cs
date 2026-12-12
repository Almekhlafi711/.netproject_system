using System.Net;
using System.Net.Http.Json;
using SmartRep.IntegrationTests.Infrastructure;
using static SmartRep.IntegrationTests.Infrastructure.SalesTestKit;

namespace SmartRep.IntegrationTests;

/// <summary>
/// F7.5 (D7.3) على SQL Server ومحاكي الـ ERP: الحد الائتماني يُقاس على رصيد العميل في الـ ERP لحظياً + فواتير المنصة غير
/// المنعكسة فيه دون ازدواج؛ وإن تعطّل الاستعلام فآخر رصيد سُحب خلال 24 ساعة بعلامة على الفاتورة، وإلا يُمنع الآجل ويبقى
/// النقدي؛ والاعتماد يعيد القياس نفسه. التعطّل يُحاكى لعميل الاختبار وحده (مسار تحكم المحاكي) فلا يمس غيره.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ErpCreditBalanceTests(SmartRepApiFactory factory)
{
    private sealed record Item(Guid ProductId, decimal Price, decimal MinPrice, decimal VanQuantity);

    private sealed record Customer(decimal Balance, decimal PendingCredit, decimal Available, decimal CreditLimit, string? CreditSource, DateTime? CreditAsOfUtc);

    private sealed record Catalog(Customer Customer, List<Item> Items, decimal RepMaxDiscount);

    private sealed record Quote(decimal Total);

    private sealed record Invoice(Guid Id, string? Number, string Status, string? Reasons);

    [Fact]
    public async Task CreditLimit_IsMeasuredOnTheLiveErpBalance_PlusOnlyTheLocalInvoicesNotYetReflectedInIt()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep1");

        await InVisitAsync(rep, async (customer, _) =>
        {
            var external = await ExternalIdAsync(customer, ct);
            await factory.ErpChangeAsync($"accounting/receivables/{external}", new { balance = 1000m, unavailable = false }, ct);

            // فاتورة آجلة محلية واحدة غير منعكسة، ثم «يرحّلها» الـ ERP قبل وقت رصيد جديد يشملها
            await using var roomy = await LimitAsync(customer, 100_000_000m, ct);
            var item = await OneUnitAsync(rep, customer, ct);
            var posted = await SellAsync(rep, customer, item.ProductId, 1, "Credit", ct);
            posted.Status.ShouldBe("Posted");
            var invoiceTotal = await ScalarAsync<decimal>("SELECT Total FROM sales.Invoices WHERE Id = @i", ct, ("i", posted.Id));
            (await ScalarAsync<string>("SELECT CreditSource FROM sales.Invoices WHERE Id = @i", ct, ("i", posted.Id))).ShouldBe("Live");

            var unreflected = await UnreflectedAsync(customer, ct);
            var live = (await CatalogAsync(rep, customer, ct)).Customer;
            live.CreditSource.ShouldBe("Live");
            live.Balance.ShouldBe(1000m + unreflected, "رصيد الـ ERP + المتبقي على فواتير المنصة غير المنعكسة فيه");

            // الـ ERP رحّلها (وقت ترحيلها هناك قبل وقت الرصيد) ورصيده صار يشملها ← لا تُعدّ مرتين
            await ExecuteAsync("UPDATE sales.Invoices SET ErpPostedAtUtc = DATEADD(minute, -1, SYSUTCDATETIME()) WHERE Id = @i", ct, ("i", posted.Id));
            await factory.ErpChangeAsync($"accounting/receivables/{external}", new { balance = 1000m + invoiceTotal }, ct);
            (await CatalogAsync(rep, customer, ct)).Customer.Balance.ShouldBe(1000m + unreflected, "الفاتورة داخلة في رصيد الـ ERP فلا تُضاف إليه");

            // رُحّلت هناك بعد وقت الرصيد ← غير منعكسة فيه بعد فتُضاف
            await ExecuteAsync("UPDATE sales.Invoices SET ErpPostedAtUtc = DATEADD(hour, 1, SYSUTCDATETIME()) WHERE Id = @i", ct, ("i", posted.Id));
            (await CatalogAsync(rep, customer, ct)).Customer.Balance.ShouldBe(1000m + invoiceTotal + unreflected);

            // والحد يُقاس عليه: حد = الرصيد كما يراه الخادم + أقل من فاتورة ← الآجلة التالية تنتظر الاعتماد لتجاوز الحد
            var balance = (await CatalogAsync(rep, customer, ct)).Customer.Balance;
            await using var tight = await LimitAsync(customer, balance + (invoiceTotal / 2), ct);
            var pending = await SellAsync(rep, customer, item.ProductId, 1, "Credit", ct);
            pending.Status.ShouldBe("PendingApproval");
            pending.Reasons.ShouldNotBeNull().ShouldContain("CreditLimit");
            await CancelAsync(rep, pending.Id, ct);
        }, ct, customerIndex: 1);
    }

    [Fact]
    public async Task ErpUnavailable_UsesTheLastPulledBalance_AndMarksTheInvoice()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep1");

        await InVisitAsync(rep, async (customer, _) =>
        {
            var external = await ExternalIdAsync(customer, ct);
            await factory.ErpChangeAsync($"accounting/receivables/{external}", new { balance = 2500m, unavailable = false }, ct);
            await using var roomy = await LimitAsync(customer, 100_000_000m, ct);
            var item = await OneUnitAsync(rep, customer, ct);
            (await CatalogAsync(rep, customer, ct)).Customer.CreditSource.ShouldBe("Live");

            // الـ ERP يتعطّل لهذا العميل: آخر رصيد سُحب (قبل لحظات) يُستعمل بعلامة
            await using var down = await UnavailableAsync(external, ct);
            var cached = (await CatalogAsync(rep, customer, ct)).Customer;
            cached.CreditSource.ShouldBe("Cached");
            cached.Balance.ShouldBe(2500m + await UnreflectedAsync(customer, ct));

            var sold = await SellAsync(rep, customer, item.ProductId, 1, "Credit", ct);
            sold.Status.ShouldBe("Posted");
            (await ScalarAsync<string>("SELECT CreditSource FROM sales.Invoices WHERE Id = @i", ct, ("i", sold.Id))).ShouldBe("Cached");
            (await ScalarAsync<int>("SELECT COUNT(*) FROM sales.Invoices WHERE Id = @i AND CreditBalanceAsOfUtc IS NOT NULL", ct, ("i", sold.Id))).ShouldBe(1);
        }, ct, customerIndex: 1);
    }

    [Fact]
    public async Task ErpUnavailable_AndTheLastBalanceOlderThan24Hours_BlocksCredit_ButCashContinues()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep1");

        await InVisitAsync(rep, async (customer, _) =>
        {
            var external = await ExternalIdAsync(customer, ct);
            await factory.ErpChangeAsync($"accounting/receivables/{external}", new { balance = 0m, unavailable = false }, ct);
            await using var roomy = await LimitAsync(customer, 100_000_000m, ct);
            var item = await OneUnitAsync(rep, customer, ct);
            await CatalogAsync(rep, customer, ct);

            await using var down = await UnavailableAsync(external, ct);
            await using var stale = await StaleAsync(customer, ct);
            var before = await ScalarAsync<int>("SELECT COUNT(*) FROM sales.Invoices WHERE CustomerId = @c", ct, ("c", customer));

            var credit = await PostKeyedAsync(rep, "/api/v1/sales/invoices", Sale(Guid.NewGuid(), customer, item.ProductId, 1, "Credit"), ct);
            credit.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            (await credit.Content.ReadAsStringAsync(ct)).ShouldContain("D7.3.CreditBalanceUnavailable");
            (await ScalarAsync<int>("SELECT COUNT(*) FROM sales.Invoices WHERE CustomerId = @c", ct, ("c", customer))).ShouldBe(before);
            (await CatalogAsync(rep, customer, ct)).Customer.CreditSource.ShouldBe("Unavailable");

            var cash = await SellAsync(rep, customer, item.ProductId, 1, "Cash", ct);
            cash.Status.ShouldBe("Posted");
            (await ScalarAsync<string>("SELECT CreditSource FROM sales.Invoices WHERE Id = @i", ct, ("i", cash.Id))).ShouldBe("None");
        }, ct, customerIndex: 1);
    }

    [Fact]
    public async Task ApprovingAPendingCreditInvoice_WhileTheErpBalanceIsUnavailableAndStale_FailsExecutionWithoutEffect()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep2");
        var supervisor = await factory.CreateClientForAsync("sup1");

        await InVisitAsync(rep, async (customer, _) =>
        {
            var external = await ExternalIdAsync(customer, ct);
            await factory.ErpChangeAsync($"accounting/receivables/{external}", new { balance = 0m, unavailable = false }, ct);
            await using var roomy = await LimitAsync(customer, 100_000_000m, ct);
            var catalog = await CatalogAsync(rep, customer, ct);
            var discount = catalog.RepMaxDiscount + 2;
            var item = catalog.Items.Where(i => i.VanQuantity >= 2 && i.Price * (1 - (discount / 100)) >= i.MinPrice).MinBy(i => i.VanQuantity);
            item.ShouldNotBeNull();

            var pending = await ReadAsync(
                await PostKeyedAsync(rep, "/api/v1/sales/invoices", Sale(Guid.NewGuid(), customer, item.ProductId, 1, "Credit", discount), ct), ct);
            pending.Status.ShouldBe("PendingApproval");
            await ApprovalExecution.OpenedAsync(supervisor, pending.Id, ct);

            await using (await UnavailableAsync(external, ct))
            await using (await StaleAsync(customer, ct))
            {
                (await supervisor.PostAsJsonAsync($"/api/v1/sales/invoices/{pending.Id}/approve", new { note = (string?)null }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
                var failed = await ApprovalExecution.WaitAsync(supervisor, pending.Id, ct);
                failed.Execution.ShouldBe("Failed");
                failed.ExecutionError.ShouldNotBeNull().ShouldContain("الـ ERP");
            }

            (await ScalarAsync<int>("SELECT COUNT(*) FROM sales.Invoices WHERE Id = @i AND Number IS NULL AND Status = N'PendingApproval'", ct, ("i", pending.Id))).ShouldBe(1);
            await CancelAsync(rep, pending.Id, ct);
        }, ct, customerIndex: 1);
    }

    [Fact]
    public async Task ReceivablesFeed_KeepsTheLastPulledBalance_ForTheOutage()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await ScalarAsync<Guid>("SELECT TOP 1 Id FROM crm.Customers WHERE ExternalId IS NOT NULL AND Status = N'Active' ORDER BY Code DESC", ct);
        var external = await ExternalIdAsync(customer, ct);

        await factory.ErpChangeAsync($"accounting/receivables/{external}", new { balance = 7777m }, ct);
        await factory.SyncAsync("accounting.receivables", ct);
        (await ScalarAsync<decimal>("SELECT Balance FROM sales.CustomerErpBalances WHERE CustomerId = @c", ct, ("c", customer))).ShouldBe(7777m);

        // التكرار آمن، والأحدث يستبدل
        await factory.SyncAsync("accounting.receivables", ct);
        await factory.ErpChangeAsync($"accounting/receivables/{external}", new { balance = 8888m }, ct);
        await factory.SyncAsync("accounting.receivables", ct);
        (await ScalarAsync<decimal>("SELECT Balance FROM sales.CustomerErpBalances WHERE CustomerId = @c", ct, ("c", customer))).ShouldBe(8888m);
        (await ScalarAsync<int>("SELECT COUNT(*) FROM sales.CustomerErpBalances WHERE CustomerId = @c", ct, ("c", customer))).ShouldBe(1);
    }

    private static Task<string> ExternalIdAsync(Guid customer, CancellationToken ct) =>
        ScalarAsync<string>("SELECT ExternalId FROM crm.Customers WHERE Id = @c", ct, ("c", customer));

    /// <summary>المتبقي على فواتير المنصة الآجلة المرحّلة غير المنعكسة في رصيد الـ ERP الآن (غير المنقولة، ولم تُرحَّل هناك قبل الآن).</summary>
    private static Task<decimal> UnreflectedAsync(Guid customer, CancellationToken ct) =>
        ScalarAsync<decimal>(
            """
            SELECT ISNULL(SUM(Balance), 0) FROM sales.Invoices
            WHERE CustomerId = @c AND Status = N'Posted' AND Balance > 0 AND IsMigrated = 0
              AND (ErpPostedAtUtc IS NULL OR ErpPostedAtUtc > SYSUTCDATETIME())
            """,
            ct, ("c", customer));

    /// <summary>الاستعلام اللحظي عن رصيد العميل يتعطّل في المحاكي حتى التخلص.</summary>
    private async Task<IAsyncDisposable> UnavailableAsync(string external, CancellationToken ct)
    {
        await factory.ErpChangeAsync($"accounting/receivables/{external}", new { unavailable = true }, ct);
        return new Restore(() => factory.ErpChangeAsync($"accounting/receivables/{external}", new { unavailable = false }, CancellationToken.None));
    }

    /// <summary>آخر رصيد سُحب للعميل وآخر مزامنة ناجحة لمسار الأرصدة صارا أقدم من 24 ساعة حتى التخلص.</summary>
    private static async Task<IAsyncDisposable> StaleAsync(Guid customer, CancellationToken ct)
    {
        await ExecuteAsync("UPDATE sales.CustomerErpBalances SET PulledAtUtc = DATEADD(hour, -25, SYSUTCDATETIME()) WHERE CustomerId = @c", ct, ("c", customer));
        var synced = await ScalarAsync<DateTime?>("SELECT MAX(LastSuccessAtUtc) FROM erp.SyncStates WHERE Feed = N'accounting.receivables'", ct);
        await ExecuteAsync("UPDATE erp.SyncStates SET LastSuccessAtUtc = DATEADD(hour, -25, SYSUTCDATETIME()) WHERE Feed = N'accounting.receivables' AND LastSuccessAtUtc IS NOT NULL", ct);
        return new Restore(() => synced is { } at
            ? ExecuteAsync("UPDATE erp.SyncStates SET LastSuccessAtUtc = @t WHERE Feed = N'accounting.receivables'", CancellationToken.None, ("t", at))
            : Task.FromResult(0));
    }

    private static async Task<IAsyncDisposable> LimitAsync(Guid customer, decimal limit, CancellationToken ct)
    {
        var original = await ScalarAsync<decimal>("SELECT CreditLimit FROM crm.Customers WHERE Id = @c", ct, ("c", customer));
        await ExecuteAsync("UPDATE crm.Customers SET CreditLimit = @l WHERE Id = @c", ct, ("l", limit), ("c", customer));
        return new Restore(() => ExecuteAsync("UPDATE crm.Customers SET CreditLimit = @l WHERE Id = @c", CancellationToken.None, ("l", original), ("c", customer)));
    }

    private static async Task<Catalog> CatalogAsync(HttpClient rep, Guid customer, CancellationToken ct) =>
        (await rep.GetFromJsonAsync<Catalog>($"/api/v1/sales/sell-catalog/{customer}", ct))!;

    private static async Task<Item> OneUnitAsync(HttpClient rep, Guid customer, CancellationToken ct) =>
        (await CatalogAsync(rep, customer, ct)).Items.Where(i => i.VanQuantity >= 3).MaxBy(i => i.VanQuantity)
        ?? throw new InvalidOperationException("لا صنف كافٍ في السيارة");

    private static async Task<Invoice> SellAsync(HttpClient rep, Guid customer, Guid product, decimal quantity, string payment, CancellationToken ct) =>
        await ReadAsync(await PostKeyedAsync(rep, "/api/v1/sales/invoices", Sale(Guid.NewGuid(), customer, product, quantity, payment), ct), ct);

    private static async Task<Invoice> ReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(ct));
        return (await response.Content.ReadFromJsonAsync<Invoice>(ct))!;
    }

    private static async Task CancelAsync(HttpClient rep, Guid invoice, CancellationToken ct) =>
        (await rep.PostAsync($"/api/v1/sales/invoices/{invoice}/cancel", null, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

    private sealed class Restore(Func<Task> restore) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await restore();
    }
}
