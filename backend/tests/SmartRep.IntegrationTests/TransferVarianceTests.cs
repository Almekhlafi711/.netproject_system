using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Inventory.Application.Variances;
using SmartRep.IntegrationTests.Infrastructure;
using SmartRep.SharedKernel.Policies;

namespace SmartRep.IntegrationTests;

/// <summary>
/// فرق استلام التحويل (F5.5) على SQL Server، بقرارات 2026-12-11 (D5.4، D5.7، D5.8، D5.9 والقرارات الستة):
/// الفرق يُقارن بكمية سند التحويل وحده، ويُسجَّل حالة لها سبب لكل سطر ومكان وحالة للبضاعة منفصلة عن المسؤولية؛ تُسمع
/// إفادة المرسل ثم يقرر معتمد مستقل؛ والتسوية حركات بتكلفة الصرف تُرحَّل مرة واحدة أو لا شيء.
/// وفي كل حالة من دورة التحويل يُفحص حفظ الكمية: المستودع + السيارات + ما في الطريق + الفروق ثابت، ولا يتغير إلا
/// بإثبات زيادة مجهولة المصدر معتمدة، وبقدرها.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class TransferVarianceTests(SmartRepApiFactory factory)
{
    private sealed record Location(Guid Id, string Kind, Guid? RepId);

    private sealed record Receipt(string Status, Guid? VarianceId, string? VarianceStatus);

    private sealed record VarianceLine(
        Guid ProductId, decimal Dispatched, decimal Reported, decimal Shortage, decimal Overage, string Reason, string Place, string Condition,
        string ClaimedAgainst, string Attribution, bool UnknownSource, decimal UnitCost);

    private sealed record VarianceMovement(Guid LocationId, decimal Quantity, decimal UnitCost, string ByName);

    private sealed record Summary(
        Guid Id, int Round, string Status, string SenderName, string ReceiverName, string StatementStatus, DateTime? StatementDueAtUtc,
        string FollowUp, string ResponsibilityStatus, decimal DocumentValue);

    private sealed record Variance(
        Summary Summary, string CustodyHolderName, string StatementPartyName, string? StatementNote, string FinancialLiability, string Evaluation,
        string? DecidedByName, string? FailureReason, bool CanSubmitStatement, bool CanRetry, List<VarianceLine> Lines, List<VarianceMovement> Movements);

    private sealed record Card(Guid Id, Guid SourceId, string Status, bool CanDecide);

    private sealed record Customer(Guid Id, double? Latitude, double? Longitude);

    private sealed record Day(List<Customer> Customers);

    private sealed record Item(Guid ProductId, decimal VanQuantity);

    private sealed record Catalog(List<Item> Items);

    private sealed record ClosingPreview(decimal ExpectedCash);

    private static readonly string[] Tolerance =
    [
        PolicyKeys.ReceiptTolerancePercent, PolicyKeys.ReceiptToleranceMaxValue, PolicyKeys.ReceiptToleranceDocumentMaxValue,
        PolicyKeys.ReceiptToleranceDailyMaxValue,
    ];

    /// <summary>
    /// نقص في الصرف: يُدّعى على المرسل فتُسمع إفادته أولاً، والأطراف لا يقررون، ثم يعتمد مدير المبيعات (D5.8) فتُرحَّل حركة
    /// واحدة على «فروق التحويل» بتكلفة الصرف وتُحسم المسؤولية التشغيلية، والمسؤولية المالية تبقى «غير محددة» (سبرنت 9).
    /// والتكرار: استلام ثانٍ، وإفادة ثانية، وإعادة حدث القرار لا تُحدث شيئاً.
    /// </summary>
    [Fact]
    public async Task ShortDispatch_HearsTheSender_ThenAnIndependentApproverSettles_OnceAtDispatchCost()
    {
        var ct = TestContext.Current.CancellationToken;
        var keeper = await factory.CreateClientForAsync("store1");
        var rep = await factory.CreateClientForAsync("rep1");
        var manager = await factory.CreateClientForAsync("salesmgr");
        var supervisor = await factory.CreateClientForAsync("sup1");
        var product = await StockedProductAsync(keeper, 30, ct);
        var van = await VanAsync("rep1", ct);
        var total = await TotalAsync(product, ct);

        var transfer = await LoadAsync(rep, keeper, product, 10, ct);
        (await TotalAsync(product, ct)).ShouldBe(total);
        var vanBefore = await QuantityAsync(van, product, ct);

        var receipt = await ReceiveAsync(rep, transfer, [(product, 8, "ShortDispatched")], ct);
        receipt.Status.ShouldBe("PendingVariance");
        receipt.VarianceStatus.ShouldBe("AwaitingStatement");
        (await QuantityAsync(van, product, ct)).ShouldBe(vanBefore + 8);
        (await TotalAsync(product, ct)).ShouldBe(total);

        var variance = await VarianceAsync(rep, receipt.VarianceId!.Value, ct);
        variance.StatementPartyName.ShouldNotBeNullOrWhiteSpace();
        variance.Summary.FollowUp.ShouldBe("Sender");
        variance.Summary.ResponsibilityStatus.ShouldBe("Undetermined");
        variance.FinancialLiability.ShouldBe("Undetermined");
        variance.CanSubmitStatement.ShouldBeFalse(); // المستلم ليس من تُطلب إفادته
        var line = variance.Lines.Single();
        (line.Dispatched, line.Reported, line.Shortage, line.Overage).ShouldBe((10m, 8m, 2m, 0m));
        line.ClaimedAgainst.ShouldBe("Sender");
        variance.Summary.StatementDueAtUtc!.Value.ShouldBeGreaterThan(DateTime.UtcNow.AddHours(23));

        // التكرار: الاستلام مرة ثانية يُرفض بلا حركة
        (await rep.PostAsJsonAsync($"/api/v1/inventory/transfers/{transfer}/receive", new { lines = (object?)null }, ct)).StatusCode
            .ShouldBe(HttpStatusCode.Conflict);
        (await QuantityAsync(van, product, ct)).ShouldBe(vanBefore + 8);

        // المستلم لا يجيب عن المرسل، والمرسل يؤكد، ولا إفادة ثانية
        (await StatementAsync(rep, variance.Summary.Id, true, null, ct)).IsSuccessStatusCode.ShouldBeFalse();
        (await StatementAsync(keeper, variance.Summary.Id, true, "صُرفت 8 فعلاً", ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await StatementAsync(keeper, variance.Summary.Id, false, "تراجع", ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await VarianceAsync(rep, variance.Summary.Id, ct)).Summary.StatementStatus.ShouldBe("Confirmed");

        // الأطراف والمشرف بلا تفويض لا يقررون؛ مدير المبيعات المستقل يعتمد
        var card = await PendingCardAsync(manager, variance.Summary.Id, ct);
        card.CanDecide.ShouldBeTrue();
        (await keeper.PostAsJsonAsync($"/api/v1/gov/approvals/{card.Id}/decide", new { decision = "Approve" }, ct)).IsSuccessStatusCode.ShouldBeFalse();
        (await supervisor.PostAsJsonAsync($"/api/v1/gov/approvals/{card.Id}/decide", new { decision = "Approve" }, ct)).IsSuccessStatusCode.ShouldBeFalse();
        (await TotalAsync(product, ct)).ShouldBe(total);
        var decided = await manager.PostAsJsonAsync($"/api/v1/gov/approvals/{card.Id}/decide", new { decision = "Approve", note = "اعتماد النقص" }, ct);
        decided.StatusCode.ShouldBe(HttpStatusCode.OK, await decided.Content.ReadAsStringAsync(ct));

        var settled = await SettledAsync(rep, variance.Summary.Id, "Settled", ct);
        settled.Summary.ResponsibilityStatus.ShouldBe("Determined");
        settled.FinancialLiability.ShouldBe("Undetermined");
        settled.DecidedByName.ShouldNotBeNull();
        var movement = settled.Movements.ShouldHaveSingleItem();
        movement.Quantity.ShouldBe(2);
        (await VarianceAsync(await factory.CreateClientForAsync("gm"), variance.Summary.Id, ct)).Movements.Single().UnitCost
            .ShouldBe(await DispatchCostAsync(transfer, product, ct)); // التكلفة لمن يملك قراءتها (F3.13)
        movement.LocationId.ShouldBe(await VarianceLocationAsync(ct));
        settled.Lines.Single().Attribution.ShouldBe("TransferVariance");
        (await StatusAsync(transfer, ct)).ShouldBe("Settled");
        (await TotalAsync(product, ct)).ShouldBe(total);
        await BalancesMatchMovementsAsync(ct);

        // إعادة حدث القرار: لا حركة ثانية
        var message = await ScalarAsync<Guid>(
            "SELECT Id FROM gov.OutboxMessages WHERE Type LIKE N'%ApprovalDecidedEvent%' AND Content LIKE N'%' + @r + N'%'", ct, ("r", card.Id.ToString()));
        await ExecuteAsync("UPDATE gov.OutboxMessages SET ProcessedOnUtc = NULL WHERE Id = @m", ct, ("m", message));
        await ErpSync.EventuallyAsync(async () => await ScalarAsync<int>("SELECT COUNT(*) FROM gov.OutboxMessages WHERE Id = @m AND ProcessedOnUtc IS NOT NULL", ct, ("m", message)) == 1, ct);
        (await ScalarAsync<int>("SELECT COUNT(*) FROM inv.Movements WHERE DocumentId = @v", ct, ("v", variance.Summary.Id))).ShouldBe(1);
        (await TotalAsync(product, ct)).ShouldBe(total);
    }

    /// <summary>
    /// التلف والفقد (القرار 1): التالف وصل ومكانه الوجهة وحالته تالف ولا يدخل الرصيد المتاح؛ والمفقود مكانه غير معروف.
    /// كلاهما لا يُدّعى فيه على أحد بعينه، وتُسمع إفادة المرسل دون أن يتحمل شيئاً، والمسؤولية غير محسومة حتى الاعتماد.
    /// </summary>
    [Fact]
    public async Task DamagedAndLost_KeepPlaceAndConditionApartFromResponsibility_UntilTheApprovedOutcome()
    {
        var ct = TestContext.Current.CancellationToken;
        var keeper = await factory.CreateClientForAsync("store1");
        var rep = await factory.CreateClientForAsync("rep2");
        var gm = await factory.CreateClientForAsync("gm");
        var (damaged, lost) = await TwoStockedProductsAsync(keeper, 30, ct);
        var van = await VanAsync("rep2", ct);

        var transfer = await LoadAsync(rep, keeper, [(damaged, 10), (lost, 6)], ct);
        var totals = (await TotalAsync(damaged, ct), await TotalAsync(lost, ct));
        var before = (await QuantityAsync(van, damaged, ct), await QuantityAsync(van, lost, ct));

        var receipt = await ReceiveAsync(rep, transfer, [(damaged, 7, "Damaged"), (lost, 5, "Lost")], ct);
        receipt.VarianceStatus.ShouldBe("AwaitingStatement"); // السياسات صفر افتراضاً: لا تسوية آلية
        (await QuantityAsync(van, damaged, ct)).ShouldBe(before.Item1 + 7);
        (await QuantityAsync(van, lost, ct)).ShouldBe(before.Item2 + 5);

        var variance = await VarianceAsync(keeper, receipt.VarianceId!.Value, ct);
        var d = variance.Lines.Single(l => l.ProductId == damaged);
        (d.Place, d.Condition, d.ClaimedAgainst).ShouldBe(("Destination", "Damaged", "Undetermined"));
        var l = variance.Lines.Single(x => x.ProductId == lost);
        (l.Place, l.Condition, l.ClaimedAgainst).ShouldBe(("Unknown", "Missing", "Undetermined"));
        variance.CustodyHolderName.ShouldBe(variance.Summary.ReceiverName);
        variance.CanSubmitStatement.ShouldBeTrue(); // المرسل تُسمع إفادته
        variance.Summary.ResponsibilityStatus.ShouldBe("Undetermined");

        (await StatementAsync(keeper, variance.Summary.Id, false, "صُرفت سليمة كاملة", ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var afterStatement = await VarianceAsync(keeper, variance.Summary.Id, ct);
        afterStatement.Summary.ResponsibilityStatus.ShouldBe("Undetermined"); // الإفادة لا تحسم ولا تحمّل
        afterStatement.Lines.ShouldAllBe(x => x.ClaimedAgainst == "Undetermined");

        var card = await PendingCardAsync(gm, variance.Summary.Id, ct);
        (await gm.PostAsJsonAsync($"/api/v1/gov/approvals/{card.Id}/decide", new { decision = "Approve" }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var settled = await SettledAsync(keeper, variance.Summary.Id, "Settled", ct);
        var location = await VarianceLocationAsync(ct);
        settled.Movements.ShouldContain(m => m.LocationId == location && m.Quantity == 3);
        settled.Movements.ShouldContain(m => m.LocationId == location && m.Quantity == 1);
        settled.Summary.ResponsibilityStatus.ShouldBe("Determined");
        settled.FinancialLiability.ShouldBe("Undetermined");
        (await QuantityAsync(van, damaged, ct)).ShouldBe(before.Item1 + 7); // التالف لا يصير متاحاً للبيع
        (await TotalAsync(damaged, ct), await TotalAsync(lost, ct)).ShouldBe(totals);
        await BalancesMatchMovementsAsync(ct);
    }

    /// <summary>
    /// نطاق الاستلام: للمندوب رصيد سابق من الصنف، والفرق يُحسب على كمية هذا التحويل وحده. الزيادة تُحفظ كاملة ولا تدخل الرصيد
    /// ولا تُباع، واعتماد جرد يجدها يُرفض حتى تُسوّى (لا إثبات مرتين)؛ وبإفادة «مؤكد» تخرج من المصدر وتدخل الوجهة مرة واحدة.
    /// </summary>
    [Fact]
    public async Task Overage_ComparesWithThisTransferOnly_IsNotSellable_BlocksACount_AndEntersOnceWhenConfirmed()
    {
        var ct = TestContext.Current.CancellationToken;
        var keeper = await factory.CreateClientForAsync("store1");
        var rep = await factory.CreateClientForAsync("rep3");
        var supervisor = await factory.CreateClientForAsync("sup2");
        var manager = await factory.CreateClientForAsync("salesmgr");
        var van = await VanAsync("rep3", ct);
        var warehouse = await WarehouseAsync(keeper, ct);
        var product = await ScalarAsync<Guid>(
            """
            SELECT TOP 1 w.ProductId FROM inv.Balances w JOIN inv.Balances v ON v.ProductId = w.ProductId AND v.LocationId = @van
            WHERE w.LocationId = @warehouse AND w.Quantity > 30 AND v.Quantity > 0 ORDER BY v.Quantity DESC
            """, ct, ("van", van), ("warehouse", warehouse));
        var prior = await QuantityAsync(van, product, ct);
        prior.ShouldBeGreaterThan(0);

        var transfer = await LoadAsync(rep, keeper, product, 10, ct);
        var total = await TotalAsync(product, ct);
        var source = await QuantityAsync(warehouse, product, ct);

        var receipt = await ReceiveAsync(rep, transfer, [(product, 12, null)], ct);
        receipt.VarianceStatus.ShouldBe("AwaitingStatement");
        (await QuantityAsync(van, product, ct)).ShouldBe(prior + 10); // لا مقارنة بالرصيد السابق ولا دخول للزيادة
        (await TotalAsync(product, ct)).ShouldBe(total);
        var variance = await VarianceAsync(keeper, receipt.VarianceId!.Value, ct);
        var line = variance.Lines.Single();
        (line.Dispatched, line.Reported, line.Shortage, line.Overage, line.Reason).ShouldBe((10m, 12m, 0m, 2m, "OverDispatched"));
        (line.Place, line.Condition).ShouldBe(("Destination", "Sound")); // معدودة في الوجهة، خارج المتاح للبيع

        // الزيادة ليست متاحة للبيع
        await InVisitAsync(rep, async customer =>
        {
            var catalog = await rep.GetFromJsonAsync<Catalog>($"/api/v1/sales/sell-catalog/{customer}", ct);
            catalog!.Items.Single(i => i.ProductId == product).VanQuantity.ShouldBe(prior + 10);
            (await PostKeyedAsync(rep, "/api/v1/sales/invoices", Sale(customer, product, prior + 11), ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        }, ct);

        // جرد يجد الزيادة: يُرفض اعتماده ما دامت معلّقة، ويُرد الجرد فلا يتغير الرصيد
        var count = await rep.PostAsJsonAsync("/api/v1/inventory/counts", new { lines = new[] { new { productId = product, quantity = prior + 12 } } }, ct);
        count.StatusCode.ShouldBe(HttpStatusCode.Created, await count.Content.ReadAsStringAsync(ct));
        var countId = await count.Content.ReadFromJsonAsync<Guid>(ct);
        var blocked = await supervisor.PostAsJsonAsync($"/api/v1/inventory/counts/{countId}/review", new { approve = true }, ct);
        blocked.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await blocked.Content.ReadAsStringAsync(ct)).ShouldContain("PendingTransferOverage");
        (await supervisor.PostAsJsonAsync($"/api/v1/inventory/counts/{countId}/review", new { approve = false, note = "زيادة تحويل معلّقة" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await QuantityAsync(van, product, ct)).ShouldBe(prior + 10);

        (await StatementAsync(keeper, variance.Summary.Id, true, "صُرفت 12 خطأً", ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var card = await PendingCardAsync(manager, variance.Summary.Id, ct);
        (await manager.PostAsJsonAsync($"/api/v1/gov/approvals/{card.Id}/decide", new { decision = "Approve" }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var settled = await SettledAsync(keeper, variance.Summary.Id, "Settled", ct);
        settled.Lines.Single().Attribution.ShouldBe("SourceToDestination");
        settled.Movements.Count.ShouldBe(2);
        (await QuantityAsync(van, product, ct)).ShouldBe(prior + 12);
        (await QuantityAsync(warehouse, product, ct)).ShouldBe(source - 2);
        (await TotalAsync(product, ct)).ShouldBe(total); // نقل لا إثبات
        await BalancesMatchMovementsAsync(ct);
    }

    /// <summary>
    /// زيادة مجهولة المصدر (القرار 5): المرسل يعترض فلا يُخرج من المصدر شيء؛ بعد الاعتماد تُثبت في الوجهة بتكلفة الصرف، مرة
    /// واحدة، وبقدرها وحده يتغير مجموع الكمية. وتسويتها تتعذر ما دام على الموقع جرد مفتوح يشمل الصنف: «تعذّر التنفيذ» بلا أي
    /// حركة، ثم إعادة التنفيذ بعد رد الجرد تسوّي مرة واحدة، ولا يعيدها الطرف.
    /// </summary>
    [Fact]
    public async Task UnknownSourceOverage_FailsWhileACountIsOpen_ThenARetryRecognisesItOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var keeper = await factory.CreateClientForAsync("store1");
        var rep = await factory.CreateClientForAsync("rep4");
        var manager = await factory.CreateClientForAsync("salesmgr");
        var gm = await factory.CreateClientForAsync("gm");
        var supervisor = await factory.CreateClientForAsync("sup2");
        var product = await StockedProductAsync(keeper, 30, ct);
        var van = await VanAsync("rep4", ct);
        var warehouse = await WarehouseAsync(keeper, ct);

        var transfer = await LoadAsync(rep, keeper, product, 5, ct);
        var total = await TotalAsync(product, ct);
        var source = await QuantityAsync(warehouse, product, ct);
        var receipt = await ReceiveAsync(rep, transfer, [(product, 6, null)], ct);
        var id = receipt.VarianceId!.Value;
        var vanAfterReceipt = await QuantityAsync(van, product, ct);

        (await StatementAsync(keeper, id, false, null, ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest); // الاعتراض بلا سبب
        (await StatementAsync(keeper, id, false, "لم تُصرف زيادة", ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await VarianceAsync(keeper, id, ct)).Lines.Single().UnknownSource.ShouldBeTrue();

        // جرد مفتوح على السيارة يشمل الصنف
        var count = await rep.PostAsJsonAsync("/api/v1/inventory/counts", new { lines = new[] { new { productId = product, quantity = vanAfterReceipt } } }, ct);
        count.StatusCode.ShouldBe(HttpStatusCode.Created, await count.Content.ReadAsStringAsync(ct));
        var countId = await count.Content.ReadFromJsonAsync<Guid>(ct);

        var card = await PendingCardAsync(manager, id, ct);
        (await manager.PostAsJsonAsync($"/api/v1/gov/approvals/{card.Id}/decide", new { decision = "Approve" }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var failed = await SettledAsync(keeper, id, "SettlementFailed", ct);
        failed.FailureReason.ShouldNotBeNullOrWhiteSpace();
        failed.Movements.ShouldBeEmpty();
        var request = await ApprovalExecution.WaitAsync(manager, id, ct);
        request.Execution.ShouldBe("Failed");
        (await QuantityAsync(van, product, ct)).ShouldBe(vanAfterReceipt);
        (await TotalAsync(product, ct)).ShouldBe(total);

        // انقطع الخادم بعد أن حُفظ التعذّر في المخزون وقبل أن يسجّله المحرك: الحدث المُعاد لا يصير «منفّذ» وما رُحّل شيء
        var message = await ScalarAsync<Guid>(
            "SELECT Id FROM gov.OutboxMessages WHERE Type LIKE N'%ApprovalDecidedEvent%' AND Content LIKE N'%' + @r + N'%'", ct, ("r", request.Id.ToString()));
        await ExecuteAsync(
            """
            DELETE FROM gov.ApprovalSteps WHERE RequestId = @r AND Action = N'ExecutionFailed';
            UPDATE gov.ApprovalRequests SET Execution = N'Pending', ExecutionError = NULL, ExecutedAtUtc = NULL WHERE Id = @r;
            UPDATE gov.OutboxMessages SET ProcessedOnUtc = NULL WHERE Id = @m;
            """, ct, ("r", request.Id), ("m", message));
        (await ApprovalExecution.WaitAsync(manager, id, ct)).Execution.ShouldBe("Failed");
        (await VarianceAsync(keeper, id, ct)).Movements.ShouldBeEmpty();

        // الجرد يُرد، ثم يعيد التنفيذ معتمد غير طرف (الطرف ممنوع)
        (await supervisor.PostAsJsonAsync($"/api/v1/inventory/counts/{countId}/review", new { approve = false, note = "يُعاد بعد تسوية الزيادة" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await keeper.PostAsync($"/api/v1/inventory/variances/{id}/retry-settlement", null, ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await VarianceAsync(gm, id, ct)).CanRetry.ShouldBeTrue();
        var retried = await gm.PostAsync($"/api/v1/inventory/variances/{id}/retry-settlement", null, ct);
        retried.StatusCode.ShouldBe(HttpStatusCode.NoContent, await retried.Content.ReadAsStringAsync(ct));
        (await gm.PostAsync($"/api/v1/inventory/variances/{id}/retry-settlement", null, ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var settled = await VarianceAsync(keeper, id, ct);
        settled.Summary.Status.ShouldBe("Settled");
        settled.DecidedByName.ShouldBe(failed.DecidedByName); // القرار لمعتمده؛ إعادة التنفيذ لا تغيّره
        settled.Lines.Single().Attribution.ShouldBe("Destination");

        // المحرك يسجّل «منفّذ» بعد «تعذّر التنفيذ»
        await ErpSync.EventuallyAsync(async () =>
            (await ApprovalExecution.BoxAsync<ApprovalExecution.Request>(manager, "History", ct)).Any(r => r.Id == request.Id && r.Execution == "Executed"), ct);
        var movement = settled.Movements.ShouldHaveSingleItem();
        (movement.LocationId, movement.Quantity).ShouldBe((van, 1m));
        (await VarianceAsync(gm, id, ct)).Movements.Single().UnitCost.ShouldBe(await DispatchCostAsync(transfer, product, ct));
        (await QuantityAsync(warehouse, product, ct)).ShouldBe(source);
        (await TotalAsync(product, ct)).ShouldBe(total + 1); // التغير الوحيد المسموح، وبقدر الزيادة المعتمدة
        await BalancesMatchMovementsAsync(ct);
    }

    /// <summary>
    /// الرفض يعيد التحويل للعدّ (D5.7): جولة جديدة بإفادة جديدة، والعدّ لا ينزل عما دخل الوجهة، ولا يُضاف إلا الفرق الموجب
    /// فوقه. والجولة بعد الرفض متنازع عليها فلا تُسوّى آلياً حتى لو سمحت السياسات.
    /// </summary>
    [Fact]
    public async Task Rejection_SendsBackForRecount_ANewRoundCannotGoBelowWhatEntered()
    {
        var ct = TestContext.Current.CancellationToken;
        var keeper = await factory.CreateClientForAsync("store1");
        var rep = await factory.CreateClientForAsync("rep1");
        var manager = await factory.CreateClientForAsync("salesmgr");
        var product = await StockedProductAsync(keeper, 30, ct);
        var van = await VanAsync("rep1", ct);

        var transfer = await LoadAsync(rep, keeper, product, 10, ct);
        var total = await TotalAsync(product, ct);
        var vanBefore = await QuantityAsync(van, product, ct);
        var first = await ReceiveAsync(rep, transfer, [(product, 7, "ShortDispatched")], ct);
        (await StatementAsync(keeper, first.VarianceId!.Value, false, "صُرفت 10", ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var card = await PendingCardAsync(manager, first.VarianceId.Value, ct);
        (await manager.PostAsJsonAsync($"/api/v1/gov/approvals/{card.Id}/decide", new { decision = "Reject", note = "أعد العدّ" }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await SettledAsync(rep, first.VarianceId.Value, "SentToRecount", ct);
        (await StatusAsync(transfer, ct)).ShouldBe("Recount");
        (await TotalAsync(product, ct)).ShouldBe(total);

        // التحويل المعاد للعدّ يظهر للمندوب في «سيارتي» لأن الإجراء عليه الآن
        var myVan = await rep.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/v1/inventory/my-van", ct);
        myVan.GetProperty("incoming").EnumerateArray()
            .ShouldContain(t => t.GetProperty("id").GetGuid() == transfer && t.GetProperty("status").GetString() == "Recount");

        // ما لم يدخل من التحويل وهو ينتظر إعادة العدّ لا يُثبت بجرد، وإلا دخل مرة بالجرد ومرة بالعدّ الجديد
        var supervisor = await factory.CreateClientForAsync("sup1");
        var count = await rep.PostAsJsonAsync("/api/v1/inventory/counts", new { lines = new[] { new { productId = product, quantity = vanBefore + 10 } } }, ct);
        count.StatusCode.ShouldBe(HttpStatusCode.Created, await count.Content.ReadAsStringAsync(ct));
        var countId = await count.Content.ReadFromJsonAsync<Guid>(ct);
        var blocked = await supervisor.PostAsJsonAsync($"/api/v1/inventory/counts/{countId}/review", new { approve = true }, ct);
        blocked.StatusCode.ShouldBe(HttpStatusCode.Conflict, await blocked.Content.ReadAsStringAsync(ct));
        (await supervisor.PostAsJsonAsync($"/api/v1/inventory/counts/{countId}/review", new { approve = false, note = "ينتظر إعادة عدّ التحويل" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await QuantityAsync(van, product, ct)).ShouldBe(vanBefore + 7);

        var below = await rep.PostAsJsonAsync($"/api/v1/inventory/transfers/{transfer}/receive",
            new { lines = new[] { new { productId = product, quantity = 6, reason = "ShortDispatched" } } }, ct);
        below.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await below.Content.ReadAsStringAsync(ct)).ShouldContain("RecountBelowEntered");

        await WithPoliciesAsync(("100", "1000000000", "1000000000", "1000000000", "24"), async () =>
        {
            var second = await ReceiveAsync(rep, transfer, [(product, 9, "Damaged")], ct);
            second.VarianceStatus.ShouldBe("AwaitingStatement"); // متنازع عليه: لا أتمتة
            (await QuantityAsync(van, product, ct)).ShouldBe(vanBefore + 9);
            var round = await VarianceAsync(keeper, second.VarianceId!.Value, ct);
            round.Summary.Round.ShouldBe(2);
            round.Summary.StatementStatus.ShouldBe("Requested");
            round.Evaluation.ShouldContain("Disputed");
            (await TotalAsync(product, ct)).ShouldBe(total);
        }, ct);
        await BalancesMatchMovementsAsync(ct);
    }

    /// <summary>
    /// عدم الرد (القرار 2): بعد المهلة يُحال الفرق للاعتماد «لم يرد»، ولا يُعد موافقة ولا يحسم مسؤولية، ويُشعَر مدير المرسل
    /// (أمين المستودع ليس مندوباً: مديرو المبيعات في فرعه)، ولا يُقبل رد بعد ذلك.
    /// </summary>
    [Fact]
    public async Task NoResponse_GoesToApproval_AsNoResponse_NotifiesTheSendersManager_AndIsNotConsent()
    {
        var ct = TestContext.Current.CancellationToken;
        var keeper = await factory.CreateClientForAsync("store1");
        var rep = await factory.CreateClientForAsync("rep2");
        var manager = await factory.CreateClientForAsync("salesmgr");
        var product = await StockedProductAsync(keeper, 30, ct);

        var transfer = await LoadAsync(rep, keeper, product, 4, ct);
        var receipt = await ReceiveAsync(rep, transfer, [(product, 3, "ShortDispatched")], ct);
        var id = receipt.VarianceId!.Value;

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<VarianceStatementExpiry>().RunAsync(ct);
        }

        (await VarianceAsync(keeper, id, ct)).Summary.Status.ShouldBe("AwaitingStatement"); // لم تنقضِ المهلة

        await ExecuteAsync("UPDATE inv.TransferVariances SET StatementDueAtUtc = DATEADD(minute, -1, SYSUTCDATETIME()) WHERE Id = @v", ct, ("v", id));
        var notified = await ScalarAsync<int>(
            "SELECT COUNT(*) FROM notify.UserNotifications n JOIN [identity].Users u ON u.Id = n.UserId WHERE u.UserName = 'salesmgr' AND n.Kind = N'inventory.variance.no-response'", ct);
        using (var scope = factory.Services.CreateScope())
        {
            (await scope.ServiceProvider.GetRequiredService<VarianceStatementExpiry>().RunAsync(ct)).ShouldBeGreaterThanOrEqualTo(1);
        }

        var variance = await VarianceAsync(keeper, id, ct);
        variance.Summary.Status.ShouldBe("AwaitingApproval");
        variance.Summary.StatementStatus.ShouldBe("NoResponse");
        variance.Summary.FollowUp.ShouldBe("Approver");
        variance.Summary.ResponsibilityStatus.ShouldBe("Undetermined");
        variance.Lines.Single().ClaimedAgainst.ShouldBe("Sender"); // ادعاء قائم لم يُقرّ به أحد
        await ErpSync.EventuallyAsync(async () => await ScalarAsync<int>(
            "SELECT COUNT(*) FROM notify.UserNotifications n JOIN [identity].Users u ON u.Id = n.UserId WHERE u.UserName = 'salesmgr' AND n.Kind = N'inventory.variance.no-response'", ct) > notified, ct);
        (await StatementAsync(keeper, id, true, "متأخر", ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await PendingCardAsync(manager, id, ct)).CanDecide.ShouldBeTrue();
    }

    /// <summary>
    /// التسامح المقيد (D5.4): داخل كل الحدود وبسبب تلف أو فقد يُسوّى آلياً باسم system:auto-tolerance في التدقيق، بالحركة
    /// والتكلفة نفسيهما، ويُحفظ الحساب وإصدار كل سياسة. وكل مانع يحيل المستند كله للسماع: سبب النقص في الصرف، النسبة، سقف
    /// المستند، ومستند مختلط فيه زيادة، مع بقاء الاستلام المطابق مسجلاً.
    /// </summary>
    [Fact]
    public async Task Tolerance_AutoSettlesOnlyInsideEveryLimit_AsTheSystem_AndAnyBlockerSendsTheWholeDocumentToHearing()
    {
        var ct = TestContext.Current.CancellationToken;
        var keeper = await factory.CreateClientForAsync("store1");
        var rep = await factory.CreateClientForAsync("rep3");
        var (product, other) = await TwoStockedProductsAsync(keeper, 40, ct);
        var van = await VanAsync("rep3", ct);
        var receiver = await ScalarAsync<Guid>("SELECT Id FROM [identity].Users WHERE UserName = 'rep3'", ct);

        var auto = await LoadAsync(rep, keeper, product, 10, ct);
        var cost = await DispatchCostAsync(auto, product, ct);
        cost.ShouldBeGreaterThan(0);
        var used = await DailyUsedAsync(receiver, ct);

        await WithPoliciesAsync(("10", (cost * 2).ToString(System.Globalization.CultureInfo.InvariantCulture),
            (cost * 2).ToString(System.Globalization.CultureInfo.InvariantCulture), (used + cost * 10).ToString(System.Globalization.CultureInfo.InvariantCulture), "24"), async () =>
        {
            // داخل الحدود: نقص 1 تالف (10%، قيمة = التكلفة)
            var total = await TotalAsync(product, ct);
            var settled = await ReceiveAsync(rep, auto, [(product, 9, "Damaged")], ct);
            settled.Status.ShouldBe("Settled");
            settled.VarianceStatus.ShouldBe("AutoSettled");
            var variance = await VarianceAsync(keeper, settled.VarianceId!.Value, ct);
            variance.Movements.ShouldHaveSingleItem().ByName.ShouldBe("system:auto-tolerance");
            (await VarianceAsync(await factory.CreateClientForAsync("gm"), variance.Summary.Id, ct)).Movements.Single().UnitCost.ShouldBe(cost);
            variance.Evaluation.ShouldContain(PolicyKeys.ReceiptToleranceDailyMaxValue); // إصدار كل سياسة محفوظ
            variance.Evaluation.ShouldContain("ModifiedAtUtc");
            variance.Evaluation.ShouldNotContain("\"DocumentValue\""); // أمين المستودع لا يرى التكلفة (F3.13)
            (await VarianceAsync(await factory.CreateClientForAsync("gm"), variance.Summary.Id, ct)).Evaluation.ShouldContain("\"DocumentValue\"");
            variance.Summary.StatementStatus.ShouldBe("NotRequested");
            (await ScalarAsync<int>(
                "SELECT COUNT(*) FROM gov.AuditLogs WHERE EntityType = N'TransferVariance' AND EntityId = @v AND UserName = N'system:auto-tolerance'", ct,
                ("v", variance.Summary.Id.ToString()))).ShouldBeGreaterThan(0);
            (await TotalAsync(product, ct)).ShouldBe(total);

            // سبب «نقص في الصرف» لا يؤتمت أبداً
            await BlockedAsync(rep, keeper, [(product, 10, 9, "ShortDispatched")], "ReasonNotEligible", ct);

            // النسبة: 2 من 10 = 20%
            await BlockedAsync(rep, keeper, [(product, 10, 8, "Damaged")], "LinePercent", ct);

            // مستند مختلط: سطر داخل الحد وسطر زيادة ← المستند كله للسماع، والمطابق والمصروف دخلا
            var vanOther = await QuantityAsync(van, other, ct);
            var mixed = await BlockedAsync(rep, keeper, [(product, 10, 9, "Damaged"), (other, 4, 5, null)], "Overage", ct);
            mixed.Lines.Count.ShouldBe(2);
            (await QuantityAsync(van, other, ct)).ShouldBe(vanOther + 4);
        }, ct);

        // سقف المستند: السطر في حدّي النسبة والقيمة، والمستند فوق سقفه
        var docCost = cost;
        await WithPoliciesAsync(("50", (docCost * 5).ToString(System.Globalization.CultureInfo.InvariantCulture),
            (docCost * 1).ToString(System.Globalization.CultureInfo.InvariantCulture), "1000000000", "24"), async () =>
        {
            await BlockedAsync(rep, keeper, [(product, 10, 8, "Lost")], "DocumentValue", ct);
        }, ct);
        await BalancesMatchMovementsAsync(ct);
    }

    /// <summary>
    /// منع التجزئة تحت التزامن (القرار 3): استلامان للمستلم نفسه في اليوم نفسه، كل منهما داخل حدوده، ومعاً فوق السقف اليومي.
    /// يمسك الاختبار قفل السقف اليومي نفسه ولا يفلته حتى ينتظر الطلبان، فيُسوّى واحد آلياً والآخر يُحال للسماع بمانع اليومي.
    /// </summary>
    [Fact]
    public async Task DailyCap_UnderConcurrency_AutoSettlesOnlyOneOfTwoOverlappingReceipts()
    {
        var ct = TestContext.Current.CancellationToken;
        var keeper = await factory.CreateClientForAsync("store1");
        var rep = await factory.CreateClientForAsync("rep4");
        var product = await StockedProductAsync(keeper, 40, ct);
        var receiver = await ScalarAsync<Guid>("SELECT Id FROM [identity].Users WHERE UserName = 'rep4'", ct);
        var first = await LoadAsync(rep, keeper, product, 10, ct);
        var second = await LoadAsync(rep, keeper, product, 10, ct);
        var cost = await DispatchCostAsync(first, product, ct);
        var used = await DailyUsedAsync(receiver, ct);
        var inv = System.Globalization.CultureInfo.InvariantCulture;

        await WithPoliciesAsync(("10", cost.ToString(inv), cost.ToString(inv), (used + cost).ToString(inv), "24"), async () =>
        {
            var total = await TotalAsync(product, ct);
            await using var gate = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
            await gate.OpenAsync(ct);
            await using var transaction = (SqlTransaction)await gate.BeginTransactionAsync(ct);
            var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
            await using (var hold = new SqlCommand(
                "DECLARE @r int; EXEC @r = sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction'; SELECT @r;", gate, transaction))
            {
                hold.Parameters.AddWithValue("res", $"inv.tolerance:{receiver:N}:{day:yyyyMMdd}"); // ToleranceLock.ResourceName
                Convert.ToInt32(await hold.ExecuteScalarAsync(ct), inv).ShouldBeGreaterThanOrEqualTo(0);
            }

            int spid;
            await using (var me = new SqlCommand("SELECT @@SPID", gate, transaction))
            {
                spid = Convert.ToInt32(await me.ExecuteScalarAsync(ct), inv);
            }

            var a = Task.Run(() => ReceiveRawAsync(rep, first, [(product, 9, "Damaged")], ct), ct);
            var b = Task.Run(() => ReceiveRawAsync(rep, second, [(product, 9, "Damaged")], ct), ct);
            var waiting = 0;
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (waiting < 2 && DateTime.UtcNow < deadline && !a.IsCompleted && !b.IsCompleted)
            {
                // سلسلة الانتظار من جلسة الاختبار: الأول ينتظر القفل، والثاني قد ينتظر الأول عند سطر رصيد السيارة
                waiting = await ScalarAsync<int>(
                    """
                    WITH chain AS (
                        SELECT session_id FROM sys.dm_exec_requests WHERE blocking_session_id = @s
                        UNION ALL
                        SELECT r.session_id FROM sys.dm_exec_requests r JOIN chain c ON r.blocking_session_id = c.session_id)
                    SELECT COUNT(*) FROM chain
                    """, ct, ("s", spid));
                if (waiting < 2)
                {
                    await Task.Delay(25, ct);
                }
            }

            var overlapped = waiting >= 2;
            await transaction.RollbackAsync(ct);
            var results = new[] { await a, await b };
            overlapped.ShouldBeTrue("لم يتداخل الاستلامان عند قفل السقف اليومي");

            results.Count(r => r.VarianceStatus == "AutoSettled").ShouldBe(1);
            var held = results.Single(r => r.VarianceStatus == "AwaitingStatement");
            (await VarianceAsync(keeper, held.VarianceId!.Value, ct)).Evaluation.ShouldContain("DailyValue");
            (await TotalAsync(product, ct)).ShouldBe(total);
        }, ct);
        await BalancesMatchMovementsAsync(ct);
    }

    /// <summary>الموقع «فروق التحويل» لا يُحوَّل منه ولا إليه: حركات التسوية وحدها تُسجَّل عليه.</summary>
    [Fact]
    public async Task TheVarianceLocation_IsNeverATransferEnd()
    {
        var ct = TestContext.Current.CancellationToken;
        var keeper = await factory.CreateClientForAsync("store1");
        var rep = await factory.CreateClientForAsync("rep2");
        var warehouse = await WarehouseAsync(keeper, ct);
        var product = await StockedProductAsync(keeper, 20, ct);

        // الموقع يُنشأ عند أول تسوية: تسوية آلية صغيرة داخل حدود مؤقتة تضمن وجوده
        var transfer0 = await LoadAsync(rep, keeper, product, 10, ct);
        var cost = await DispatchCostAsync(transfer0, product, ct);
        var receiver = await ScalarAsync<Guid>("SELECT Id FROM [identity].Users WHERE UserName = 'rep2'", ct);
        var used = await DailyUsedAsync(receiver, ct);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        await WithPoliciesAsync(("10", cost.ToString(inv), cost.ToString(inv), (used + cost).ToString(inv), "24"),
            async () => (await ReceiveAsync(rep, transfer0, [(product, 9, "Lost")], ct)).VarianceStatus.ShouldBe("AutoSettled"), ct);
        var location = await VarianceLocationAsync(ct);

        var transfer = await keeper.PostAsJsonAsync("/api/v1/inventory/transfers",
            new { fromLocationId = warehouse, toLocationId = location, lines = new[] { new { productId = product, quantity = 1 } } }, ct);
        transfer.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await transfer.Content.ReadAsStringAsync(ct)).ShouldContain("VarianceLocation");

        // لا يُعرض بين المواقع، ولا يُنشأ موقع ببادئته المحجوزة فيلتقط حركات الفروق
        (await keeper.GetFromJsonAsync<List<Location>>("/api/v1/inventory/locations", ct))!.ShouldNotContain(l => l.Id == location);
        (await keeper.PostAsJsonAsync("/api/v1/inventory/locations", new { kind = "Warehouse", code = "VAR-TEST", name = "مستودع" }, ct)).StatusCode
            .ShouldBe(HttpStatusCode.BadRequest);
    }

    // ---------------- مساعدات ----------------

    private static async Task<Variance> BlockedAsync(
        HttpClient rep, HttpClient keeper, (Guid Product, decimal Dispatched, decimal Reported, string? Reason)[] lines, string blocker, CancellationToken ct)
    {
        var transfer = await LoadAsync(rep, keeper, lines.Select(l => (l.Product, l.Dispatched)).ToArray(), ct);
        var receipt = await ReceiveAsync(rep, transfer, lines.Select(l => (l.Product, l.Reported, l.Reason)).ToArray(), ct);
        receipt.VarianceStatus.ShouldBe("AwaitingStatement", blocker);
        var variance = await VarianceAsync(keeper, receipt.VarianceId!.Value, ct);
        variance.Evaluation.ShouldContain(blocker);
        variance.Movements.ShouldBeEmpty();
        return variance;
    }

    private async Task WithPoliciesAsync((string Percent, string Line, string Document, string Daily, string Hours) values, Func<Task> work, CancellationToken ct)
    {
        var gm = await factory.CreateClientForAsync("gm");
        string[] set = [values.Percent, values.Line, values.Document, values.Daily];
        try
        {
            for (var i = 0; i < Tolerance.Length; i++)
            {
                var put = await gm.PutAsJsonAsync($"/api/v1/gov/policies/{Tolerance[i]}", new { value = set[i] }, ct);
                put.StatusCode.ShouldBe(HttpStatusCode.NoContent, await put.Content.ReadAsStringAsync(ct));
            }

            await work();
        }
        finally
        {
            foreach (var key in Tolerance)
            {
                (await gm.PutAsJsonAsync($"/api/v1/gov/policies/{key}", new { value = "0" }, CancellationToken.None)).EnsureSuccessStatusCode();
            }
        }
    }

    private static Task<decimal> DailyUsedAsync(Guid receiver, CancellationToken ct) =>
        ScalarAsync<decimal>(
            "SELECT ISNULL(SUM(DocumentValue), 0) FROM inv.TransferVariances WHERE ReceiverId = @r AND BusinessDay = @d AND Status = N'AutoSettled'", ct,
            ("r", receiver), ("d", DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3)).ToDateTime(TimeOnly.MinValue)));

    private static async Task<Receipt> ReceiveAsync(HttpClient rep, Guid transfer, (Guid Product, decimal Quantity, string? Reason)[] lines, CancellationToken ct)
    {
        var response = await rep.PostAsJsonAsync($"/api/v1/inventory/transfers/{transfer}/receive",
            new { lines = lines.Select(l => new { productId = l.Product, quantity = l.Quantity, reason = l.Reason }), note = (string?)null }, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(ct));
        return (await response.Content.ReadFromJsonAsync<Receipt>(ct))!;
    }

    private static Task<Receipt> ReceiveRawAsync(HttpClient rep, Guid transfer, (Guid Product, decimal Quantity, string? Reason)[] lines, CancellationToken ct) =>
        ReceiveAsync(rep, transfer, lines, ct);

    private static Task<HttpResponseMessage> StatementAsync(HttpClient client, Guid id, bool confirm, string? note, CancellationToken ct) =>
        client.PostAsJsonAsync($"/api/v1/inventory/variances/{id}/statement", new { confirm, note }, ct);

    private static async Task<Variance> VarianceAsync(HttpClient client, Guid id, CancellationToken ct)
    {
        var response = await client.GetAsync($"/api/v1/inventory/variances/{id}", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(ct));
        return (await response.Content.ReadFromJsonAsync<Variance>(ct))!;
    }

    private static async Task<Variance> SettledAsync(HttpClient client, Guid id, string status, CancellationToken ct)
    {
        await ErpSync.EventuallyAsync(async () => (await VarianceAsync(client, id, ct)).Summary.Status == status, ct);
        return await VarianceAsync(client, id, ct);
    }

    /// <summary>طلب الاعتماد الذي يفتحه الـ Outbox من حدث الحالة، كما يراه المعتمد.</summary>
    private static async Task<Card> PendingCardAsync(HttpClient approver, Guid varianceId, CancellationToken ct)
    {
        Card? card = null;
        await ErpSync.EventuallyAsync(async () =>
        {
            card = (await ApprovalExecution.BoxAsync<Card>(approver, "Pending", ct)).FirstOrDefault(c => c.SourceId == varianceId);
            return card is not null;
        }, ct);
        return card!;
    }

    private static Task<Guid> LoadAsync(HttpClient rep, HttpClient keeper, Guid product, decimal quantity, CancellationToken ct) =>
        LoadAsync(rep, keeper, [(product, quantity)], ct);

    private static async Task<Guid> LoadAsync(HttpClient rep, HttpClient keeper, (Guid Product, decimal Quantity)[] lines, CancellationToken ct)
    {
        var requested = await rep.PostAsJsonAsync("/api/v1/inventory/requests",
            new { lines = lines.Select(l => new { productId = l.Product, quantity = l.Quantity }) }, ct);
        requested.StatusCode.ShouldBe(HttpStatusCode.Created, await requested.Content.ReadAsStringAsync(ct));
        var request = await requested.Content.ReadFromJsonAsync<Guid>(ct);
        var loaded = await keeper.PostAsJsonAsync($"/api/v1/inventory/requests/{request}/load", new { lines = (object?)null }, ct);
        loaded.StatusCode.ShouldBe(HttpStatusCode.OK, await loaded.Content.ReadAsStringAsync(ct));
        return await loaded.Content.ReadFromJsonAsync<Guid>(ct);
    }

    private static async Task<Guid> StockedProductAsync(HttpClient keeper, decimal minimum, CancellationToken ct) =>
        (await TwoStockedProductsAsync(keeper, minimum, ct)).First;

    private static async Task<(Guid First, Guid Second)> TwoStockedProductsAsync(HttpClient keeper, decimal minimum, CancellationToken ct)
    {
        var warehouse = await WarehouseAsync(keeper, ct);
        var ids = new List<Guid>();
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            "SELECT TOP 2 b.ProductId FROM inv.Balances b WHERE b.LocationId = @w AND b.Quantity > @m AND EXISTS (SELECT 1 FROM inv.Movements m WHERE m.ProductId = b.ProductId AND m.UnitCost > 0) ORDER BY b.Quantity DESC", connection);
        command.Parameters.AddWithValue("w", warehouse);
        command.Parameters.AddWithValue("m", minimum);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            ids.Add(reader.GetGuid(0));
        }

        ids.Count.ShouldBe(2, "يلزم صنفان في المستودع");
        return (ids[0], ids[1]);
    }

    private static async Task<Guid> WarehouseAsync(HttpClient keeper, CancellationToken ct) =>
        (await keeper.GetFromJsonAsync<List<Location>>("/api/v1/inventory/locations", ct))!.First(l => l.Kind == "Warehouse").Id;

    private static Task<Guid> VanAsync(string userName, CancellationToken ct) =>
        ScalarAsync<Guid>(
            "SELECT l.Id FROM inv.Locations l JOIN [identity].Users u ON u.Id = l.RepId WHERE l.Kind = 'Van' AND u.UserName = @u", ct, ("u", userName));

    private static Task<Guid> VarianceLocationAsync(CancellationToken ct) =>
        ScalarAsync<Guid>("SELECT TOP 1 Id FROM inv.Locations WHERE Kind = N'Variance'", ct);

    private static Task<decimal> QuantityAsync(Guid location, Guid product, CancellationToken ct) =>
        ScalarAsync<decimal>("SELECT ISNULL(SUM(Quantity), 0) FROM inv.Balances WHERE LocationId = @l AND ProductId = @p", ct, ("l", location), ("p", product));

    private static Task<decimal> DispatchCostAsync(Guid transfer, Guid product, CancellationToken ct) =>
        ScalarAsync<decimal>("SELECT UnitCost FROM inv.TransferLines WHERE StockTransferId = @t AND ProductId = @p", ct, ("t", transfer), ("p", product));

    private static Task<string> StatusAsync(Guid transfer, CancellationToken ct) =>
        ScalarAsync<string>("SELECT Status FROM inv.Transfers WHERE Id = @t", ct, ("t", transfer));

    /// <summary>
    /// حفظ الكمية: كل الأرصدة (المستودعات والسيارات وفروق التحويل) + ما لم يدخل وجهته بعد من تحويل مفتوح (في الطريق، بانتظار
    /// تسوية الفرق، أو إعادة العدّ). الزيادة لا تُحسب حتى تُسوّى، والنقص المسوّى صار رصيداً على «فروق التحويل».
    /// </summary>
    private static Task<decimal> TotalAsync(Guid product, CancellationToken ct) =>
        ScalarAsync<decimal>(
            """
            SELECT (SELECT ISNULL(SUM(Quantity), 0) FROM inv.Balances WHERE ProductId = @p)
                 + (SELECT ISNULL(SUM(l.Dispatched - l.Entered), 0) FROM inv.TransferLines l JOIN inv.Transfers t ON t.Id = l.StockTransferId
                    WHERE l.ProductId = @p AND t.Status IN (N'InTransit', N'PendingVariance', N'Recount'))
            """, ct, ("p", product));

    private static async Task BalancesMatchMovementsAsync(CancellationToken ct) =>
        (await ScalarAsync<int>(
            """
            SELECT COUNT(*) FROM inv.Balances b
            WHERE b.Quantity <> (SELECT ISNULL(SUM(m.Quantity), 0) FROM inv.Movements m WHERE m.LocationId = b.LocationId AND m.ProductId = b.ProductId)
            """, ct)).ShouldBe(0);

    private static async Task InVisitAsync(HttpClient rep, Func<Guid, Task> work, CancellationToken ct)
    {
        var day = await rep.GetFromJsonAsync<Day>("/api/v1/field/me/day", ct);
        var customer = day!.Customers.First(c => c.Latitude.HasValue);
        var at = new { latitude = customer.Latitude!.Value, longitude = customer.Longitude!.Value, accuracyMeters = 8.0, isMocked = false };
        (await rep.PostAsJsonAsync("/api/v1/field/me/trip/start", new { position = at }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var visit = await rep.PostAsJsonAsync("/api/v1/field/me/visits", new { customerId = customer.Id, position = at }, ct);
        visit.StatusCode.ShouldBe(HttpStatusCode.OK);
        var visitId = await visit.Content.ReadFromJsonAsync<Guid>(ct);
        try
        {
            await work(customer.Id);
        }
        finally
        {
            await rep.PostAsJsonAsync($"/api/v1/field/me/visits/{visitId}/checkout", new { outcome = "NoOrder" }, ct);
            var preview = await rep.GetFromJsonAsync<ClosingPreview>("/api/v1/field/me/closing", ct);
            (await rep.PostAsJsonAsync("/api/v1/field/me/closing", new { actualCash = preview!.ExpectedCash }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    private static object Sale(Guid customerId, Guid productId, decimal quantity) =>
        new { documentId = Guid.NewGuid(), customerId, paymentType = "Cash", lines = new[] { new { productId, quantity, discountPercent = 0 } } };

    private static async Task<HttpResponseMessage> PostKeyedAsync(HttpClient client, string url, object body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await client.SendAsync(request, ct);
    }

    private static async Task ExecuteAsync(string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<T> ScalarAsync<T>(string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var scalar = await command.ExecuteScalarAsync(ct);
        return scalar is T typed ? typed : (T)Convert.ChangeType(scalar!, typeof(T), System.Globalization.CultureInfo.InvariantCulture);
    }
}
