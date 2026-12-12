using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// البيع الميداني والتحصيل والمرتجع (الدورة S5): الترحيل برقم رسمي مع خصم مخزون السيارة في معاملة واحدة،
/// ومنع التكرار (NFR-12)، وإيقاف الخصم المتجاوز للصلاحية حتى الاعتماد (BR-06، BR-02)، والحد الأدنى للسعر (BR-05)،
/// ومطابقة توزيع السند (BR-08)، والمرتجع المعتمد الذي يعيد المخزون ويصدر إشعاراً دائناً (FR-12).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class SalesTests(SmartRepApiFactory factory)
{
    private sealed record Customer(Guid Id, string Name, double? Latitude, double? Longitude);

    private sealed record Day(List<Customer> Customers);

    private sealed record Item(Guid ProductId, string Name, decimal Price, decimal MinPrice, decimal VanQuantity);

    private sealed record SellCustomer(decimal Available, bool CreditHold);

    private sealed record Catalog(List<Item> Items, decimal RepMaxDiscount, bool VisitMatches, SellCustomer Customer);

    private sealed record Quote(decimal Total, bool RequiresApproval, List<string> Blocking);

    private sealed record EngineDecision(string Status, bool Final);

    private sealed record ReturnRow(Guid Id, string? Number, decimal CreditNoteAmount);

    private sealed record Created(Guid Id, string? Number, string Status, string Reasons, Guid? ReceiptId);

    private sealed record Line(Guid ProductId, decimal Quantity, decimal ReturnedQuantity);

    private sealed record Invoice(Guid Id, string? Number, string Status, decimal Total, decimal Paid, decimal Returned, decimal Balance, List<Line> Lines);

    private sealed record Balance(Guid ProductId, decimal Quantity);

    private sealed record MyVan(List<Balance> Stock);

    private sealed record Receipt(Guid Id, string Number);

    private sealed record Decision(Guid Id, string? Number, decimal CreditNoteAmount);

    private sealed record Entry(string Kind, string Number, decimal Debit, decimal Credit);

    private sealed record Statement(decimal Closing, List<Entry> Entries);

    [Fact]
    public async Task Sell_Approve_Collect_Return()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep2");
        var supervisor = await factory.CreateClientForAsync("sup1");

        var day = await rep.GetFromJsonAsync<Day>("/api/v1/field/me/day", ct);

        // عميل له ائتمان متاح: الفاتورة الآجلة في الخطوة 3 تحتاج اعتماد الخصم وحده (مستوى المشرف)، لا تجاوز الحد
        Customer? customer = null;
        foreach (var candidate in day!.Customers.Where(c => c.Latitude.HasValue))
        {
            var info = await rep.GetFromJsonAsync<Catalog>($"/api/v1/sales/sell-catalog/{candidate.Id}", ct);
            if (info!.Customer is { CreditHold: false, Available: >= 500_000 })
            {
                customer = candidate;
                break;
            }
        }

        customer.ShouldNotBeNull("يلزم عميل في خطة اليوم له ائتمان متاح");
        var at = new { latitude = customer.Latitude!.Value, longitude = customer.Longitude!.Value, accuracyMeters = 8.0, isMocked = false };

        // BR-10: لا بيع بلا رحلة وزيارة مفتوحة للعميل
        var noVisit = await PostKeyed(rep, "/api/v1/sales/invoices", new { documentId = Guid.NewGuid(), customerId = customer.Id, paymentType = "Cash", lines = new[] { new { productId = Guid.NewGuid(), quantity = 1, discountPercent = 0 } } }, ct);
        noVisit.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        (await rep.PostAsJsonAsync("/api/v1/field/me/trip/start", new { position = at }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var visit = await rep.PostAsJsonAsync("/api/v1/field/me/visits", new { customerId = customer.Id, position = at }, ct);
        visit.StatusCode.ShouldBe(HttpStatusCode.OK);
        var visitId = await visit.Content.ReadFromJsonAsync<Guid>(ct);

        var catalog = await rep.GetFromJsonAsync<Catalog>($"/api/v1/sales/sell-catalog/{customer.Id}", ct);
        catalog!.VisitMatches.ShouldBeTrue();
        var item = catalog.Items.First(i => i.VanQuantity >= 4);
        var vanBefore = item.VanQuantity;

        // 1) بيع نقدي: رقم رسمي + سند قبض تلقائي + خصم المخزون في المعاملة نفسها
        var cashBody = new { documentId = Guid.NewGuid(), customerId = customer.Id, paymentType = "Cash", lines = new[] { new { productId = item.ProductId, quantity = 2, discountPercent = 0 } } };
        (await rep.PostAsJsonAsync("/api/v1/sales/invoices", cashBody, ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest); // بلا مفتاح عدم التكرار
        var key = Guid.NewGuid().ToString();
        var cash = await PostKeyed(rep, "/api/v1/sales/invoices", cashBody, ct, key);
        cash.StatusCode.ShouldBe(HttpStatusCode.Created);
        var cashInvoice = await cash.Content.ReadFromJsonAsync<Created>(ct);
        cashInvoice!.Status.ShouldBe("Posted");
        cashInvoice.Number!.ShouldStartWith("INV-");
        cashInvoice.ReceiptId.ShouldNotBeNull();

        // NFR-12: إعادة الإرسال بنفس المفتاح تعيد النتيجة نفسها ولا تنشئ فاتورة ثانية
        var replay = await PostKeyed(rep, "/api/v1/sales/invoices", cashBody, ct, key);
        (await replay.Content.ReadFromJsonAsync<Created>(ct))!.Id.ShouldBe(cashInvoice.Id);
        (await VanQty(rep, item.ProductId, ct)).ShouldBe(vanBefore - 2);

        var paid = await rep.GetFromJsonAsync<Invoice>($"/api/v1/sales/invoices/{cashInvoice.Id}", ct);
        paid!.Balance.ShouldBe(0);

        // 2) BR-05: سعر دون الحد الأدنى مرفوض نهائياً
        var below = await PostKeyed(rep, "/api/v1/sales/invoices", new { documentId = Guid.NewGuid(), customerId = customer.Id, paymentType = "Cash", lines = new[] { new { productId = item.ProductId, quantity = 1, discountPercent = 15 } } }, ct);
        below.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        // 3) BR-06: خصم يتجاوز صلاحية المندوب ← بانتظار الاعتماد، بلا رقم ولا أثر مخزني
        var discount = catalog.RepMaxDiscount + 2;
        var quote = await (await rep.PostAsJsonAsync("/api/v1/sales/quote", new { customerId = customer.Id, paymentType = "Credit", lines = new[] { new { productId = item.ProductId, quantity = 1, discountPercent = discount } } }, ct))
            .Content.ReadFromJsonAsync<Quote>(ct);
        quote!.RequiresApproval.ShouldBeTrue();
        quote.Blocking.ShouldBeEmpty();
        // F2.2b: طلبها يُفتح في الخلفية بعد حفظها بثوانٍ. القرار من شاشتها قبل ذلك يقول هذا لا «غير موجود» فحسب (F2.11)؛
        // ويُمسك فتحه هنا بقيد مؤقت فلا يعتمد الفحص على التوقيت
        var hold = $"CK_Test_Hold_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync($"ALTER TABLE gov.ApprovalRequests WITH NOCHECK ADD CONSTRAINT {hold} CHECK (Type <> N'SalesInvoice')", ct);
        Created? pending;
        try
        {
            pending = await (await PostKeyed(rep, "/api/v1/sales/invoices", new { documentId = Guid.NewGuid(), customerId = customer.Id, paymentType = "Credit", lines = new[] { new { productId = item.ProductId, quantity = 1, discountPercent = discount } } }, ct))
                .Content.ReadFromJsonAsync<Created>(ct);
            var early = await supervisor.PostAsJsonAsync($"/api/v1/sales/invoices/{pending!.Id}/approve", new { note = (string?)null }, ct);
            early.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await early.Content.ReadAsStringAsync(ct)).ShouldContain("Approval.NotOpen");
        }
        finally
        {
            await ExecuteAsync($"ALTER TABLE gov.ApprovalRequests DROP CONSTRAINT IF EXISTS {hold}", ct);
        }

        pending!.Status.ShouldBe("PendingApproval");
        pending.Number.ShouldBeNull();
        pending.Reasons.ShouldContain("Discount");
        (await VanQty(rep, item.ProductId, ct)).ShouldBe(vanBefore - 2);

        // BR-02: المندوب لا يعتمد، والمشرف يعتمد فتُرحَّل ويُخصم المخزون (بعد أن يُفتح طلبها من حدث حفظها، F2.2b)
        await ApprovalExecution.OpenedAsync(supervisor, pending.Id, ct);
        (await rep.PostAsJsonAsync($"/api/v1/sales/invoices/{pending.Id}/approve", new { note = (string?)null }, ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var approved = await supervisor.PostAsJsonAsync($"/api/v1/sales/invoices/{pending.Id}/approve", new { note = "عميل استراتيجي" }, ct);
        approved.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await approved.Content.ReadFromJsonAsync<EngineDecision>(ct))!.Final.ShouldBeTrue(); // القرار عبر محرك الاعتماد (FR-38)
        (await ApprovalExecution.WaitAsync(supervisor, pending.Id, ct)).Execution.ShouldBe("Executed"); // والأثر يليه (F2.2)
        (await rep.GetFromJsonAsync<Invoice>($"/api/v1/sales/invoices/{pending.Id}", ct))!.Number!.ShouldStartWith("INV-");
        (await VanQty(rep, item.ProductId, ct)).ShouldBe(vanBefore - 3);

        // 4) BR-08: توزيع لا يساوي المبلغ مرفوض، والمطابق يُرحَّل ويخفّض رصيد الفاتورة
        var credit = await rep.GetFromJsonAsync<Invoice>($"/api/v1/sales/invoices/{pending.Id}", ct);
        var part = Math.Floor(credit!.Balance / 2);
        var mismatch = await PostKeyed(rep, "/api/v1/sales/receipts", new { documentId = Guid.NewGuid(), customerId = customer.Id, amount = part, method = "Cash", allocations = new[] { new { invoiceId = credit.Id, amount = part - 1 } } }, ct);
        mismatch.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var receipt = await PostKeyed(rep, "/api/v1/sales/receipts", new { documentId = Guid.NewGuid(), customerId = customer.Id, amount = part, method = "Cash", allocations = new[] { new { invoiceId = credit.Id, amount = part } } }, ct);
        receipt.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await receipt.Content.ReadFromJsonAsync<Receipt>(ct))!.Number.ShouldStartWith("RCP-");
        (await rep.GetFromJsonAsync<Invoice>($"/api/v1/sales/invoices/{credit.Id}", ct))!.Balance.ShouldBe(credit.Balance - part);

        // 5) مرتجع وحدة سليمة من الفاتورة النقدية (المسددة): يعود للسيارة ويصدر إشعار دائن
        var ret = await PostKeyed(rep, "/api/v1/sales/returns", new { documentId = Guid.NewGuid(), invoiceId = cashInvoice.Id, reason = "طلب العميل", lines = new[] { new { productId = item.ProductId, quantity = 3, condition = "Sound" } } }, ct);
        ret.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity); // أكثر من المباع
        var created = await PostKeyed(rep, "/api/v1/sales/returns", new { documentId = Guid.NewGuid(), invoiceId = cashInvoice.Id, reason = "طلب العميل", lines = new[] { new { productId = item.ProductId, quantity = 1, condition = "Sound" } } }, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var returnId = await created.Content.ReadFromJsonAsync<Guid>(ct);
        await ApprovalExecution.OpenedAsync(supervisor, returnId, ct);
        var decision = await (await supervisor.PostAsJsonAsync($"/api/v1/sales/returns/{returnId}/approve", new { note = (string?)null }, ct)).Content.ReadFromJsonAsync<EngineDecision>(ct);
        decision!.Final.ShouldBeTrue();
        (await ApprovalExecution.WaitAsync(supervisor, returnId, ct)).Execution.ShouldBe("Executed");
        var posted = (await supervisor.GetFromJsonAsync<List<ReturnRow>>($"/api/v1/sales/returns?invoiceId={cashInvoice.Id}", ct))!.Single(r => r.Id == returnId);
        posted.Number!.ShouldStartWith("SRT-");
        posted.CreditNoteAmount.ShouldBeGreaterThan(0);
        (await VanQty(rep, item.ProductId, ct)).ShouldBe(vanBefore - 2);
        (await rep.GetFromJsonAsync<Invoice>($"/api/v1/sales/invoices/{cashInvoice.Id}", ct))!.Lines.Single(l => l.ProductId == item.ProductId).ReturnedQuantity.ShouldBe(1);

        // كشف الحساب يعرض الحركات كلها بالرصيد الجاري
        var statement = await supervisor.GetFromJsonAsync<Statement>($"/api/v1/sales/customers/{customer.Id}/statement", ct);
        statement!.Entries.ShouldContain(e => e.Kind == "Return" && e.Credit > 0);
        statement.Entries.ShouldContain(e => e.Number == cashInvoice.Number);

        (await rep.PostAsJsonAsync($"/api/v1/field/me/visits/{visitId}/checkout", new { outcome = "Sale" }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        // UC-19: من حصّل نقداً لا يُقفل رحلته بالمسار المختصر، بل بالإغلاق اليومي بالنقد الفعلي
        (await rep.PostAsJsonAsync("/api/v1/field/me/trip/close", new { position = (object?)null }, ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var preview = await rep.GetFromJsonAsync<ClosingPreview>("/api/v1/field/me/closing", ct);
        preview!.ExpectedCash.ShouldBeGreaterThan(0);
        var closing = await rep.PostAsJsonAsync("/api/v1/field/me/closing", new { actualCash = preview.ExpectedCash }, ct);
        closing.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await closing.Content.ReadFromJsonAsync<ClosingResult>(ct))!.Status.ShouldBe("Closed");
    }

    private sealed record ClosingPreview(decimal ExpectedCash);

    private sealed record ClosingResult(string Status, decimal Variance);

    private static async Task ExecuteAsync(string sql, CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<HttpResponseMessage> PostKeyed(HttpClient client, string url, object body, CancellationToken ct, string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return await client.SendAsync(request, ct);
    }

    private static async Task<decimal> VanQty(HttpClient client, Guid productId, CancellationToken ct) =>
        (await client.GetFromJsonAsync<MyVan>("/api/v1/inventory/my-van", ct))!.Stock.SingleOrDefault(b => b.ProductId == productId)?.Quantity ?? 0;
}
