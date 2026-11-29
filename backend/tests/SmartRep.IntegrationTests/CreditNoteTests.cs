using System.Net;
using System.Net.Http.Json;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// الإشعار الدائن على فاتورة مرحّلة (UC-13، BR-07): يصدره مدير المبيعات وحده بسببه، يُخصم من رصيد الفاتورة ضمن حدها،
/// ويظهر في كشف حساب العميل حركة دائنة، وتحمّله الربحية عملية مستقلة تخفّض صافي المبيعات.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class CreditNoteTests(SmartRepApiFactory factory)
{
    private sealed record InvoiceRow(Guid Id, string? Number, decimal Balance);

    private sealed record InvoiceList(List<InvoiceRow> Items);

    private sealed record CreditRef(string Number, decimal Amount, decimal AppliedToInvoice, bool FromReturn);

    private sealed record Invoice(Guid Id, Guid CustomerId, decimal Total, decimal Balance, decimal Credited, decimal Creditable, bool CanCreditNote, List<CreditRef> CreditNotes);

    private sealed record Result(Guid Id, string Number, decimal Amount, decimal AppliedToInvoice, decimal CustomerCredit, decimal InvoiceBalance);

    private sealed record StatementEntry(string Kind, string Number, decimal Credit);

    private sealed record Statement(List<StatementEntry> Entries);

    private sealed record NoteRow(string Number, string Source);

    private sealed record NoteList(List<NoteRow> Items, int TotalCount, int PeriodCount);

    private sealed record OpStatement(decimal NetSales, decimal NetProfit);

    private sealed record Op(string Source, OpStatement Statement);

    [Fact]
    public async Task CreditNote_ReducesTheInvoice_WithinItsLimit_AndFlowsToStatementAndProfit()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");
        var rep = await factory.CreateClientForAsync("rep1");

        var list = (await manager.GetFromJsonAsync<InvoiceList>("/api/v1/sales/invoices?settlement=Open&page=1&pageSize=100", ct))!;
        var target = list.Items.First(i => i.Balance > 1_000);
        var before = (await manager.GetFromJsonAsync<Invoice>($"/api/v1/sales/invoices/{target.Id}", ct))!;
        before.CanCreditNote.ShouldBeTrue();

        // المندوب لا يصدر إشعاراً دائناً، والسبب إلزامي، وما يتجاوز حد الفاتورة مرفوض بقاعدته
        (await rep.PostAsJsonAsync($"/api/v1/sales/invoices/{target.Id}/credit-notes", new { amount = 1_000, reason = "خطأ في سعر الفاتورة" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await manager.PostAsJsonAsync($"/api/v1/sales/invoices/{target.Id}/credit-notes", new { amount = 1_000, reason = "" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await manager.PostAsJsonAsync($"/api/v1/sales/invoices/{target.Id}/credit-notes", new { amount = before.Creditable + 1, reason = "تسوية تجارية مع العميل" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        var response = await manager.PostAsJsonAsync($"/api/v1/sales/invoices/{target.Id}/credit-notes", new { amount = 500, reason = "خطأ في سعر الفاتورة: اختبار" }, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var note = (await response.Content.ReadFromJsonAsync<Result>(ct))!;
        note.Number.ShouldStartWith("CRN-");
        note.AppliedToInvoice.ShouldBe(500);
        note.CustomerCredit.ShouldBe(0);

        var after = (await manager.GetFromJsonAsync<Invoice>($"/api/v1/sales/invoices/{target.Id}", ct))!;
        after.Balance.ShouldBe(before.Balance - 500);
        after.Credited.ShouldBe(before.Credited + 500);
        after.Creditable.ShouldBe(before.Creditable - 500);
        after.CreditNotes.ShouldContain(c => c.Number == note.Number && !c.FromReturn);

        var statement = (await manager.GetFromJsonAsync<Statement>($"/api/v1/sales/customers/{after.CustomerId}/statement", ct))!;
        statement.Entries.ShouldContain(e => e.Kind == "CreditNote" && e.Number == note.Number && e.Credit == 500);

        // سجل الإشعارات: يظهر ضمن التصحيحات المالية لا ضمن الناتجة عن مرتجعات
        var adjustments = (await manager.GetFromJsonAsync<NoteList>($"/api/v1/sales/credit-notes?source=Adjustment&search={note.Number}", ct))!;
        adjustments.Items.ShouldContain(n => n.Number == note.Number && n.Source == "Adjustment");
        var fromReturns = (await manager.GetFromJsonAsync<NoteList>($"/api/v1/sales/credit-notes?source=Return&search={note.Number}", ct))!;
        fromReturns.Items.ShouldBeEmpty();

        // الربحية: عملية مستقلة تخفّض صافي المبيعات بالجزء بلا ضريبة
        var op = await WaitForAsync<Op>(manager, $"/api/v1/profit/operations/{note.Id}", _ => true, ct);
        op.Source.ShouldBe("CreditNote");
        op.Statement.NetSales.ShouldBeLessThan(0);
        op.Statement.NetSales.ShouldBeGreaterThanOrEqualTo(-500);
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
