using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// الحوكمة الميدانية (الدورة S6): المصروف بمستند وحد القبول التلقائي، منع الإغلاق مع عملية معلّقة،
/// دورة الاعتماد متعددة المستويات (المشرف ثم مدير المبيعات) وفصل المهام (BR-02)، العهدة من الطلب إلى التسوية،
/// إشعارات القرار للمنشئ، ثم الإغلاق اليومي بالمطابقة (UC-19).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class GovernanceApprovalTests(SmartRepApiFactory factory)
{
    // صورة PNG حقيقية بحجم بكسل واحد (تجتاز فحص المحتوى الفعلي للمرفقات)
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=");

    private sealed record ExpenseResult(Guid Id, string Status);

    private sealed record Card(Guid Id, string Type, Guid SourceId, int CurrentLevel, int RequiredLevel, string Status, bool CanDecide);

    private sealed record Decision(Guid RequestId, string Status, int CurrentLevel, bool Final);

    private sealed record Custody(Guid Id, string Status);

    private sealed record Preview(decimal ExpectedCash, decimal Reimbursement, int PendingOperations);

    private sealed record Closing(string Status, decimal Variance);

    private sealed record Alert(string Kind, string Title);

    private sealed record Feed(int Unread, List<Alert> Items);

    [Fact]
    public async Task Expenses_MultiLevelApproval_Custody_Closing()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep4");
        var supervisor = await factory.CreateClientForAsync("sup2");
        var manager = await factory.CreateClientForAsync("salesmgr");
        var keeper = await factory.CreateClientForAsync("store1");

        var at = new { latitude = 15.3198, longitude = 44.1863, accuracyMeters = 8.0, isMocked = false };
        (await rep.PostAsJsonAsync("/api/v1/field/me/trip/start", new { position = at }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // 1) مصروف صغير يُقبل تلقائياً، وكبير بلا مستند مرفوض، وكبير بمستند ينتظر الاعتماد
        (await Expense(rep, "Fuel", 5_000, "وقود الصباح", null, ct)).Status.ShouldBe("Approved");
        var noDoc = await PostExpense(rep, "Maintenance", 50_000, "تغيير إطار", null, ct);
        noDoc.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var pendingExpense = await Expense(rep, "Maintenance", 50_000, "تغيير إطار", Png, ct);
        pendingExpense.Status.ShouldBe("PendingApproval");

        // 2) لا إغلاق يوم وفيه عملية معلّقة (UC-19)
        (await rep.GetFromJsonAsync<Preview>("/api/v1/field/me/closing", ct))!.PendingOperations.ShouldBe(1);
        (await rep.PostAsJsonAsync("/api/v1/field/me/closing", new { actualCash = 0 }, ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        // 3) المشرف يراه في «بانتظار قراري»، والمندوب لا يملك القرار
        await ApprovalExecution.OpenedAsync(supervisor, pendingExpense.Id, ct); // طلبه يُفتح من حدث حفظه (F2.2b)
        var inbox = await supervisor.GetFromJsonAsync<List<Card>>("/api/v1/gov/approvals?box=Mine", ct);
        var expenseCard = inbox!.Single(c => c.SourceId == pendingExpense.Id);
        expenseCard.CanDecide.ShouldBeTrue();
        (await rep.PostAsJsonAsync($"/api/v1/gov/approvals/{expenseCard.Id}/decide", new { decision = "Approve" }, ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await supervisor.PostAsJsonAsync($"/api/v1/gov/approvals/{expenseCard.Id}/decide", new { decision = "Reject" }, ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest); // الرفض بلا سبب
        var approved = await (await supervisor.PostAsJsonAsync($"/api/v1/gov/approvals/{expenseCard.Id}/decide", new { decision = "Approve" }, ct)).Content.ReadFromJsonAsync<Decision>(ct);
        approved!.Final.ShouldBeTrue();
        (await ApprovalExecution.WaitAsync(supervisor, pendingExpense.Id, ct)).Execution.ShouldBe("Executed"); // الأثر يلي القرار (F2.2)

        // 4) عهدة نقدية مليون ريال: فوق حد المشرف ← مستويان
        var custodyResponse = await rep.PostAsJsonAsync("/api/v1/field/custodies", new { kind = "Cash", title = "سلفة مصروفات رحلة الحديدة", amount = 1_000_000 }, ct);
        custodyResponse.StatusCode.ShouldBe(HttpStatusCode.Created);
        var custodyId = await custodyResponse.Content.ReadFromJsonAsync<Guid>(ct);
        await ApprovalExecution.OpenedAsync(supervisor, custodyId, ct);
        var custodyCard = (await supervisor.GetFromJsonAsync<List<Card>>("/api/v1/gov/approvals?box=Mine", ct))!.Single(c => c.SourceId == custodyId);
        custodyCard.RequiredLevel.ShouldBe(2);

        var first = await (await supervisor.PostAsJsonAsync($"/api/v1/gov/approvals/{custodyCard.Id}/decide", new { decision = "Approve", note = "موافق من جهتي" }, ct)).Content.ReadFromJsonAsync<Decision>(ct);
        first!.Final.ShouldBeFalse();
        first.CurrentLevel.ShouldBe(2);
        (await supervisor.PostAsJsonAsync($"/api/v1/gov/approvals/{custodyCard.Id}/decide", new { decision = "Approve" }, ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var final = await (await manager.PostAsJsonAsync($"/api/v1/gov/approvals/{custodyCard.Id}/decide", new { decision = "Approve" }, ct)).Content.ReadFromJsonAsync<Decision>(ct);
        final!.Final.ShouldBeTrue();
        (await ApprovalExecution.WaitAsync(manager, custodyId, ct)).Execution.ShouldBe("Executed");

        // 5) التسليم ثم التسوية بإرجاع المتبقي
        (await keeper.PostAsync($"/api/v1/field/custodies/{custodyId}/deliver", null, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using (var settle = new MultipartFormDataContent { { new StringContent("200000"), "settledAmount" }, { new StringContent("صُرف 800 ألف بمستندات"), "note" } })
        {
            (await keeper.PostAsync($"/api/v1/field/custodies/{custodyId}/settle", settle, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        var custodies = await rep.GetFromJsonAsync<List<Custody>>("/api/v1/field/custodies", ct);
        custodies!.Single(c => c.Id == custodyId).Status.ShouldBe("Settled");

        // 6) المنشئ يصله إشعار بكل قرار
        var feed = await rep.GetFromJsonAsync<Feed>("/api/v1/notify/alerts", ct);
        feed!.Items.ShouldContain(a => a.Kind == "approval.approve");

        // 7) الإغلاق: لا تحصيل نقدي، والمصروفات المعتمدة (55 ألفاً) مستحقة للمندوب؛ الفعلي صفر ← يُقفل فوراً
        var preview = await rep.GetFromJsonAsync<Preview>("/api/v1/field/me/closing", ct);
        preview!.ExpectedCash.ShouldBe(0);
        preview.Reimbursement.ShouldBe(55_000);
        var closing = await (await rep.PostAsJsonAsync("/api/v1/field/me/closing", new { actualCash = 0 }, ct)).Content.ReadFromJsonAsync<Closing>(ct);
        closing!.Status.ShouldBe("Closed");
    }

    private static async Task<HttpResponseMessage> PostExpense(HttpClient client, string category, decimal amount, string description, byte[]? file, CancellationToken ct)
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent(category), "category" },
            { new StringContent(amount.ToString(System.Globalization.CultureInfo.InvariantCulture)), "amount" },
            { new StringContent(description), "description" },
        };
        if (file is not null)
        {
            var content = new ByteArrayContent(file);
            content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(content, "file", "receipt.png");
        }

        return await client.PostAsync("/api/v1/field/me/expenses", form, ct);
    }

    private static async Task<ExpenseResult> Expense(HttpClient client, string category, decimal amount, string description, byte[]? file, CancellationToken ct)
    {
        var response = await PostExpense(client, category, amount, description, file, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<ExpenseResult>(ct))!;
    }
}
