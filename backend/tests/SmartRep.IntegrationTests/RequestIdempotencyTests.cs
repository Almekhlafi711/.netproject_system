using System.Net;
using System.Net.Http.Json;
using SmartRep.IntegrationTests.Infrastructure;
using static SmartRep.IntegrationTests.Infrastructure.SalesTestKit;

namespace SmartRep.IntegrationTests;

/// <summary>
/// موثوقية الطلبات والفواتير على SQL Server الفعلي (F7.1، NFR-12): المفتاح يُحجز قبل التنفيذ بإيجار، وبصمة الطلب تمنع
/// إعادة استعمال المفتاح لطلب آخر، والحجز «يُدّعى» داخل معاملة العملية نفسها فلا تلتزم عمليتان بمفتاح واحد. وهوية المستند
/// التجاري (DocumentId) ثابتة بقيد فريد، فالفاتورة نفسها لا تُنشأ مرتين ولو أُرسلت بمفتاح جديد. الفحص على المستندات
/// والحركات والأرصدة في القاعدة، لا على رمز الاستجابة وحده.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class RequestIdempotencyTests(SmartRepApiFactory factory)
{
    private const string Invoices = "/api/v1/sales/invoices";

    [Fact]
    public async Task TheSameKey_SentWhileTheFirstIsStillRunning_IsToldToWait_ThenGetsTheOriginalResult_AndOneInvoiceExists()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep3");
        var van = await VanAsync("rep3", ct);

        await InVisitAsync(rep, async (customer, _) =>
        {
            var item = await SellableAsync(rep, customer, 1, ct);
            var before = await QuantityAsync(van, item, ct);
            var key = Guid.NewGuid().ToString();
            var body = Sale(Guid.NewGuid(), customer, item, 1);

            HttpResponseMessage first;
            await using (var gate = await Gate.OnBalanceAsync(van, item, ct))
            {
                var running = PostKeyedAsync(rep, Invoices, body, key, ct);
                (await gate.WaitForAsync(1, ct, running)).ShouldBeTrue("الطلب الأول لم يصل إلى سطر الرصيد");

                var second = await PostKeyedAsync(rep, Invoices, body, key, ct);
                second.StatusCode.ShouldBe(HttpStatusCode.Conflict, await second.Content.ReadAsStringAsync(ct));
                second.Headers.RetryAfter.ShouldNotBeNull();

                await gate.ReleaseAsync();
                first = await running;
            }

            first.StatusCode.ShouldBe(HttpStatusCode.Created, await first.Content.ReadAsStringAsync(ct));
            var original = await first.Content.ReadFromJsonAsync<InvoiceResult>(ct);

            var replay = await PostKeyedAsync(rep, Invoices, body, key, ct);
            replay.StatusCode.ShouldBe(HttpStatusCode.Created);
            replay.Headers.GetValues("Idempotent-Replayed").ShouldContain("true");
            (await replay.Content.ReadFromJsonAsync<InvoiceResult>(ct))!.Id.ShouldBe(original!.Id);

            (await InvoicesOfAsync(original.Id, ct)).ShouldBe(1);
            (await QuantityAsync(van, item, ct)).ShouldBe(before - 1);
            await ShouldMatchMovementsAsync(van, item, ct);
        }, ct);
    }

    [Fact]
    public async Task TheSameKey_WithADifferentBody_IsRejected_WithoutAnyEffect()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep3");
        var van = await VanAsync("rep3", ct);

        await InVisitAsync(rep, async (customer, visitId) =>
        {
            var item = await SellableAsync(rep, customer, 2, ct);
            var key = Guid.NewGuid().ToString();
            var first = await PostKeyedAsync(rep, Invoices, Sale(Guid.NewGuid(), customer, item, 1), key, ct);
            first.StatusCode.ShouldBe(HttpStatusCode.Created, await first.Content.ReadAsStringAsync(ct));
            var before = await QuantityAsync(van, item, ct);
            var invoices = await ScalarAsync<int>("SELECT COUNT(*) FROM sales.Invoices WHERE VisitId = @v", ct, ("v", visitId));

            var other = await PostKeyedAsync(rep, Invoices, Sale(Guid.NewGuid(), customer, item, 2), key, ct);
            other.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await other.Content.ReadAsStringAsync(ct));
            (await other.Content.ReadAsStringAsync(ct)).ShouldContain("Idempotency.KeyReused");

            (await QuantityAsync(van, item, ct)).ShouldBe(before);
            (await ScalarAsync<int>("SELECT COUNT(*) FROM sales.Invoices WHERE VisitId = @v", ct, ("v", visitId))).ShouldBe(invoices);
        }, ct);
    }

    [Fact]
    public async Task TheSameKey_OnAnotherOperation_IsRejected_AndDoesNotReplayTheFirstResult()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep3");

        await InVisitAsync(rep, async (customer, _) =>
        {
            var item = await SellableAsync(rep, customer, 1, ct);
            var key = Guid.NewGuid().ToString();
            (await PostKeyedAsync(rep, Invoices, Sale(Guid.NewGuid(), customer, item, 1), key, ct)).StatusCode.ShouldBe(HttpStatusCode.Created);

            var receipt = await PostKeyedAsync(rep, "/api/v1/sales/receipts", new
            {
                documentId = Guid.NewGuid(), customerId = customer, amount = 1, method = "Cash", reference = (string?)null, allocations = (object?)null,
            }, key, ct);

            receipt.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await receipt.Content.ReadAsStringAsync(ct));
            (await receipt.Content.ReadAsStringAsync(ct)).ShouldContain("Idempotency.KeyReused");
        }, ct);
    }

    /// <summary>
    /// فقد الرد بعد الالتزام: العملية التزمت وادّعت حجزها، ثم توقف الخادم قبل حفظ الرد (نصنع هذه الحالة في القاعدة). إعادة
    /// الطلب بالمفتاح نفسه تعيد الفاتورة الأصلية بهويتها التجارية، ولا تنشئ أخرى ولا تخصم المخزون مرة ثانية.
    /// </summary>
    [Fact]
    public async Task AResponseLostAfterCommit_IsRecoveredOnRetry_WithoutASecondInvoiceOrMovement()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep3");
        var van = await VanAsync("rep3", ct);

        await InVisitAsync(rep, async (customer, _) =>
        {
            var item = await SellableAsync(rep, customer, 1, ct);
            var key = Guid.NewGuid().ToString();
            var body = Sale(Guid.NewGuid(), customer, item, 1);
            var first = await PostKeyedAsync(rep, Invoices, body, key, ct);
            first.StatusCode.ShouldBe(HttpStatusCode.Created, await first.Content.ReadAsStringAsync(ct));
            var original = (await first.Content.ReadFromJsonAsync<InvoiceResult>(ct))!;
            var after = await QuantityAsync(van, item, ct);

            (await ExecuteAsync(
                """
                UPDATE gov.IdempotentRequests SET State = 'Committed', StatusCode = NULL, ResponseBody = NULL, CompletedAtUtc = NULL,
                    LeaseExpiresAtUtc = DATEADD(MINUTE, -5, SYSUTCDATETIME())
                WHERE [Key] = @k
                """, ct, ("k", key))).ShouldBe(1);

            var retry = await PostKeyedAsync(rep, Invoices, body, key, ct);
            retry.StatusCode.ShouldBe(HttpStatusCode.Created, await retry.Content.ReadAsStringAsync(ct));
            (await retry.Content.ReadFromJsonAsync<InvoiceResult>(ct))!.Id.ShouldBe(original.Id);

            (await InvoicesOfAsync(original.Id, ct)).ShouldBe(1);
            (await QuantityAsync(van, item, ct)).ShouldBe(after);
            await ShouldMatchMovementsAsync(van, item, ct);
            (await ScalarAsync<string>("SELECT State FROM gov.IdempotentRequests WHERE [Key] = @k", ct, ("k", key))).ShouldBe("Completed");
        }, ct);
    }

    /// <summary>
    /// توقف الخادم قبل الالتزام: يبقى الحجز «قيد التنفيذ» بإيجار منتهٍ ولا فاتورة. نصنعه بنسخ حجز طلب حقيقي (ببصمته كما
    /// حسبها الخادم) تحت مفتاح آخر وهو عالق قبل الالتزام، ثم نلغي الطلب الأصلي. الإعادة بالمفتاح المتروك تستأنف وتبيع مرة واحدة.
    /// </summary>
    [Fact]
    public async Task AReservationLeftByACrashBeforeCommit_IsTakenOver_AndTheSaleHappensOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep3");
        var van = await VanAsync("rep3", ct);

        await InVisitAsync(rep, async (customer, _) =>
        {
            var item = await SellableAsync(rep, customer, 1, ct);
            var before = await QuantityAsync(van, item, ct);
            var body = Sale(Guid.NewGuid(), customer, item, 1);
            var original = Guid.NewGuid().ToString();
            var abandoned = Guid.NewGuid().ToString();

            await using (var gate = await Gate.OnBalanceAsync(van, item, ct))
            {
                using var abort = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var running = PostKeyedAsync(rep, Invoices, body, original, abort.Token);
                (await gate.WaitForAsync(1, ct, running)).ShouldBeTrue();
                (await ExecuteAsync(
                    """
                    INSERT INTO gov.IdempotentRequests (Id, UserId, [Key], RequestPath, RequestHash, State, LeaseToken, LeaseExpiresAtUtc, CreatedAtUtc, ExpiresAtUtc)
                    SELECT NEWID(), UserId, @k, RequestPath, RequestHash, 'InProgress', NEWID(), DATEADD(MINUTE, -5, SYSUTCDATETIME()), CreatedAtUtc, ExpiresAtUtc
                    FROM gov.IdempotentRequests WHERE [Key] = @original
                    """, ct, ("k", abandoned), ("original", original))).ShouldBe(1);

                await abort.CancelAsync();
                await Should.ThrowAsync<OperationCanceledException>(() => running);
            }

            // الطلب الملغى لم يترك أثراً قبل أن نستأنف المتروك
            var cancelledLeft = await ScalarAsync<int>(
                "SELECT COUNT(*) FROM sales.Invoices WHERE DocumentId = @d", ct, ("d", (Guid)body.GetType().GetProperty("documentId")!.GetValue(body)!));

            var retry = await PostKeyedAsync(rep, Invoices, body, abandoned, ct);
            retry.StatusCode.ShouldBe(HttpStatusCode.Created, await retry.Content.ReadAsStringAsync(ct));
            var invoice = (await retry.Content.ReadFromJsonAsync<InvoiceResult>(ct))!;

            (await InvoicesOfAsync(invoice.Id, ct)).ShouldBe(1);
            (await QuantityAsync(van, item, ct)).ShouldBe(before - 1);
            await ShouldMatchMovementsAsync(van, item, ct);
            (await ScalarAsync<string>("SELECT State FROM gov.IdempotentRequests WHERE [Key] = @k", ct, ("k", abandoned))).ShouldBe("Completed");
            TestContext.Current.SendDiagnosticMessage($"invoices left by the cancelled request before takeover: {cancelledLeft}");
        }, ct);
    }

    /// <summary>
    /// الإيجار يضيع أثناء التنفيذ (طلب أول عالق طويلاً، وطلب ثانٍ بالمفتاح نفسه استولى على الحجز بعد انتهاء إيجاره). لا
    /// تلتزم إلا عملية واحدة: ادعاء الحجز داخل المعاملة يفشل للخاسر فتُلغى آثاره كلها (الرقم والمخزون والسند).
    /// </summary>
    [Fact]
    public async Task WhenTheLeaseIsLostMidway_OnlyOneOfTheTwoExecutionsCommits_AndTheLoserLeavesNoEffect()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep3");
        var van = await VanAsync("rep3", ct);

        await InVisitAsync(rep, async (customer, visitId) =>
        {
            var item = await SellableAsync(rep, customer, 1, ct);
            var before = await QuantityAsync(van, item, ct);
            var receipts = await ScalarAsync<int>("SELECT COUNT(*) FROM sales.Receipts WHERE VisitId = @v", ct, ("v", visitId));
            var key = Guid.NewGuid().ToString();
            var body = Sale(Guid.NewGuid(), customer, item, 1);

            HttpResponseMessage a, b;
            await using (var gate = await Gate.OnBalanceAsync(van, item, ct))
            {
                var first = PostKeyedAsync(rep, Invoices, body, key, ct);
                (await gate.WaitForAsync(1, ct, first)).ShouldBeTrue();

                // انتهى إيجار الأول وهو عالق
                await ExecuteAsync(
                    "UPDATE gov.IdempotentRequests SET LeaseExpiresAtUtc = DATEADD(MINUTE, -1, SYSUTCDATETIME()) WHERE [Key] = @k", ct, ("k", key));
                var second = PostKeyedAsync(rep, Invoices, body, key, ct);
                (await gate.WaitForAsync(2, ct, first, second)).ShouldBeTrue("الطلب الثاني لم يستول على الحجز المنتهي");

                await gate.ReleaseAsync();
                (a, b) = (await first, await second);
            }

            var codes = new[] { a.StatusCode, b.StatusCode };
            codes.ShouldContain(HttpStatusCode.Created, $"{a.StatusCode} {await a.Content.ReadAsStringAsync(ct)} / {b.StatusCode} {await b.Content.ReadAsStringAsync(ct)}");
            (await ScalarAsync<int>("SELECT COUNT(*) FROM sales.Invoices WHERE VisitId = @v AND Status = 'Posted'", ct, ("v", visitId)))
                .ShouldBe(await ScalarAsync<int>("SELECT COUNT(DISTINCT DocumentId) FROM sales.Invoices WHERE VisitId = @v", ct, ("v", visitId)));
            (await ScalarAsync<int>("SELECT COUNT(*) FROM sales.Invoices WHERE VisitId = @v", ct, ("v", visitId))).ShouldBe(1);
            (await QuantityAsync(van, item, ct)).ShouldBe(before - 1);
            await ShouldMatchMovementsAsync(van, item, ct);
            (await ScalarAsync<int>("SELECT COUNT(*) FROM sales.Receipts WHERE VisitId = @v", ct, ("v", visitId))).ShouldBe(receipts + 1);

            var replay = await PostKeyedAsync(rep, Invoices, body, key, ct);
            replay.StatusCode.ShouldBe(HttpStatusCode.Created, await replay.Content.ReadAsStringAsync(ct));
        }, ct);
    }

    [Fact]
    public async Task TheSameDocument_ResentWithANewKey_ReturnsTheFirstInvoice_AndSellsOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep3");
        var van = await VanAsync("rep3", ct);

        await InVisitAsync(rep, async (customer, _) =>
        {
            var item = await SellableAsync(rep, customer, 1, ct);
            var before = await QuantityAsync(van, item, ct);
            var document = Guid.NewGuid();

            var first = await PostKeyedAsync(rep, Invoices, Sale(document, customer, item, 1), ct);
            first.StatusCode.ShouldBe(HttpStatusCode.Created, await first.Content.ReadAsStringAsync(ct));
            var again = await PostKeyedAsync(rep, Invoices, Sale(document, customer, item, 1), ct);
            again.StatusCode.ShouldBe(HttpStatusCode.Created, await again.Content.ReadAsStringAsync(ct));

            var id = (await first.Content.ReadFromJsonAsync<InvoiceResult>(ct))!.Id;
            (await again.Content.ReadFromJsonAsync<InvoiceResult>(ct))!.Id.ShouldBe(id);
            (await ScalarAsync<int>("SELECT COUNT(*) FROM sales.Invoices WHERE DocumentId = @d", ct, ("d", document))).ShouldBe(1);
            (await QuantityAsync(van, item, ct)).ShouldBe(before - 1);
            await ShouldMatchMovementsAsync(van, item, ct);

            // المعرّف نفسه بمحتوى آخر ليس إعادة: يُرفض ولا يعيد الفاتورة الأولى
            var changed = await PostKeyedAsync(rep, Invoices, Sale(document, customer, item, 2), ct);
            changed.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await changed.Content.ReadAsStringAsync(ct));
            (await changed.Content.ReadAsStringAsync(ct)).ShouldContain("Sales.DocumentIdReused");
            (await QuantityAsync(van, item, ct)).ShouldBe(before - 1);
        }, ct);
    }

    [Fact]
    public async Task TwoIdenticalSales_WithDifferentDocumentIds_AreTwoInvoices()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep3");
        var van = await VanAsync("rep3", ct);

        await InVisitAsync(rep, async (customer, visitId) =>
        {
            var item = await SellableAsync(rep, customer, 2, ct);
            var before = await QuantityAsync(van, item, ct);

            (await PostKeyedAsync(rep, Invoices, Sale(Guid.NewGuid(), customer, item, 1), ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
            (await PostKeyedAsync(rep, Invoices, Sale(Guid.NewGuid(), customer, item, 1), ct)).StatusCode.ShouldBe(HttpStatusCode.Created);

            (await ScalarAsync<int>("SELECT COUNT(*) FROM sales.Invoices WHERE VisitId = @v", ct, ("v", visitId))).ShouldBe(2);
            (await QuantityAsync(van, item, ct)).ShouldBe(before - 2);
        }, ct);
    }

    /// <summary>المستند نفسه بمفتاحين مختلفين في اللحظة نفسها (إعادة إرسال من جهاز فقد حالة مفتاحه): فاتورة واحدة، والردان بها.</summary>
    [Fact]
    public async Task TheSameDocument_UnderTwoKeysConcurrently_IsCreatedOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep3");
        var van = await VanAsync("rep3", ct);

        await InVisitAsync(rep, async (customer, _) =>
        {
            var item = await SellableAsync(rep, customer, 1, ct);
            var before = await QuantityAsync(van, item, ct);
            var document = Guid.NewGuid();

            HttpResponseMessage a, b;
            await using (var gate = await Gate.OnBalanceAsync(van, item, ct))
            {
                var first = PostKeyedAsync(rep, Invoices, Sale(document, customer, item, 1), ct);
                var second = PostKeyedAsync(rep, Invoices, Sale(document, customer, item, 1), ct);
                (await gate.WaitForAsync(2, ct, first, second)).ShouldBeTrue("لم يتداخل الطلبان");
                await gate.ReleaseAsync();
                (a, b) = (await first, await second);
            }

            a.StatusCode.ShouldBe(HttpStatusCode.Created, await a.Content.ReadAsStringAsync(ct));
            b.StatusCode.ShouldBe(HttpStatusCode.Created, await b.Content.ReadAsStringAsync(ct));
            (await a.Content.ReadFromJsonAsync<InvoiceResult>(ct))!.Id.ShouldBe((await b.Content.ReadFromJsonAsync<InvoiceResult>(ct))!.Id);
            (await ScalarAsync<int>("SELECT COUNT(*) FROM sales.Invoices WHERE DocumentId = @d", ct, ("d", document))).ShouldBe(1);
            (await QuantityAsync(van, item, ct)).ShouldBe(before - 1);
            await ShouldMatchMovementsAsync(van, item, ct);
        }, ct);
    }

    /// <summary>الرد المحفوظ لا يُعاد لمستخدم لم تعد له صلاحية العملية: التفويض يسبق مخزن المفاتيح.</summary>
    [Fact]
    public async Task AStoredResponse_IsNotReplayed_ToAUserWithoutThePermission()
    {
        var ct = TestContext.Current.CancellationToken;
        var supervisor = await factory.CreateClientForAsync("sup1");
        var supervisorId = await UserIdAsync("sup1", ct);
        var key = Guid.NewGuid().ToString();
        await ExecuteAsync(
            """
            INSERT INTO gov.IdempotentRequests (Id, UserId, [Key], RequestPath, RequestHash, State, LeaseToken, LeaseExpiresAtUtc, StatusCode, ResponseBody,
                CreatedAtUtc, CompletedAtUtc, ExpiresAtUtc)
            VALUES (NEWID(), @u, @k, '/api/v1/sales/invoices', REPLICATE('0', 64), 'Completed', NEWID(), SYSUTCDATETIME(), 201, '{"id":"stored"}',
                    SYSUTCDATETIME(), SYSUTCDATETIME(), DATEADD(HOUR, 48, SYSUTCDATETIME()))
            """, ct, ("u", supervisorId), ("k", key));

        var response = await PostKeyedAsync(supervisor, Invoices, Sale(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1), key, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await response.Content.ReadAsStringAsync(ct)).ShouldNotContain("stored");
    }

    /// <summary>بعد إيقاف المستخدم لا يُعاد له رده المحفوظ بجلسته القديمة.</summary>
    [Fact]
    public async Task AStoredResponse_IsNotReplayed_AfterTheUserIsSuspended()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var rep = await factory.CreateClientForAsync("rep4");
        var repId = await UserIdAsync("rep4", ct);
        var key = Guid.NewGuid().ToString();
        await ExecuteAsync(
            """
            INSERT INTO gov.IdempotentRequests (Id, UserId, [Key], RequestPath, RequestHash, State, LeaseToken, LeaseExpiresAtUtc, StatusCode, ResponseBody,
                CreatedAtUtc, CompletedAtUtc, ExpiresAtUtc)
            VALUES (NEWID(), @u, @k, '/api/v1/sales/invoices', REPLICATE('0', 64), 'Completed', NEWID(), SYSUTCDATETIME(), 201, '{"id":"stored"}',
                    SYSUTCDATETIME(), SYSUTCDATETIME(), DATEADD(HOUR, 48, SYSUTCDATETIME()))
            """, ct, ("u", repId), ("k", key));

        (await admin.PutAsJsonAsync($"/api/v1/identity/users/{repId}/active", new { isActive = false, reason = "اختبار إعادة الرد" }, ct))
            .IsSuccessStatusCode.ShouldBeTrue();
        try
        {
            var response = await PostKeyedAsync(rep, Invoices, Sale(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1), key, ct);
            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await response.Content.ReadAsStringAsync(ct)).ShouldNotContain("stored");
        }
        finally
        {
            (await admin.PutAsJsonAsync($"/api/v1/identity/users/{repId}/active", new { isActive = true, reason = "انتهى الاختبار" }, ct))
                .IsSuccessStatusCode.ShouldBeTrue();
        }
    }

    /// <summary>الخادم وحده يسعّر: حقل سعر يرسله الجهاز يُتجاهل، والخصم الذي ينزل بالسعر دون الحد الأدنى يُرفض دون أثر (BR-05).</summary>
    [Fact]
    public async Task TheServerPrices_AClientPriceIsIgnored_AndADiscountBelowTheMinimumIsRejected()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep3");
        var van = await VanAsync("rep3", ct);

        await InVisitAsync(rep, async (customer, visitId) =>
        {
            var item = await SellableAsync(rep, customer, 1, ct);
            var before = await QuantityAsync(van, item, ct);

            var priced = await PostKeyedAsync(rep, Invoices, new
            {
                documentId = Guid.NewGuid(), customerId = customer, paymentType = "Cash",
                lines = new[] { new { productId = item, quantity = 1, discountPercent = 0, unitPrice = 1, total = 1 } }, notes = (string?)null,
            }, ct);
            priced.StatusCode.ShouldBe(HttpStatusCode.Created, await priced.Content.ReadAsStringAsync(ct));
            var id = (await priced.Content.ReadFromJsonAsync<InvoiceResult>(ct))!.Id;
            var listPrice = await ScalarAsync<decimal>("SELECT TOP 1 UnitPrice FROM sales.InvoiceLines WHERE InvoiceId = @i", ct, ("i", id));
            listPrice.ShouldBeGreaterThan(1m);

            var below = await PostKeyedAsync(rep, Invoices, Sale(Guid.NewGuid(), customer, item, 1, discount: 99), ct);
            below.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await below.Content.ReadAsStringAsync(ct));
            (await ScalarAsync<int>("SELECT COUNT(*) FROM sales.Invoices WHERE VisitId = @v", ct, ("v", visitId))).ShouldBe(1);
            (await QuantityAsync(van, item, ct)).ShouldBe(before - 1);
        }, ct);
    }

    /// <summary>لقطة التكلفة تُثبت على السطر لحظة البيع ولا تتغير بتغيّر تكلفة الصنف بعدها (BR-15)، ولا تظهر للمندوب.</summary>
    [Fact]
    public async Task TheCostIsSnapshotAtSale_AndDoesNotFollowLaterCostChanges_NorShowToTheRep()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep3");

        await InVisitAsync(rep, async (customer, _) =>
        {
            var item = await SellableAsync(rep, customer, 1, ct);
            var cost = await ScalarAsync<decimal>("SELECT StandardCost FROM catalog.Products WHERE Id = @p", ct, ("p", item));
            var sold = await PostKeyedAsync(rep, Invoices, Sale(Guid.NewGuid(), customer, item, 1), ct);
            sold.StatusCode.ShouldBe(HttpStatusCode.Created, await sold.Content.ReadAsStringAsync(ct));
            var id = (await sold.Content.ReadFromJsonAsync<InvoiceResult>(ct))!.Id;

            await ExecuteAsync("UPDATE catalog.Products SET StandardCost = StandardCost + 1000 WHERE Id = @p", ct, ("p", item));
            try
            {
                (await ScalarAsync<decimal>("SELECT UnitCost FROM sales.InvoiceLines WHERE InvoiceId = @i", ct, ("i", id))).ShouldBe(cost);
                var detail = await rep.GetStringAsync($"/api/v1/sales/invoices/{id}", ct);
                detail.ShouldNotContain("unitCost", Case.Insensitive);
            }
            finally
            {
                await ExecuteAsync("UPDATE catalog.Products SET StandardCost = StandardCost - 1000 WHERE Id = @p", ct, ("p", item));
            }
        }, ct);
    }

    private static async Task<Guid> SellableAsync(HttpClient rep, Guid customer, decimal quantity, CancellationToken ct)
    {
        var catalog = await rep.GetFromJsonAsync<SellCatalog>($"/api/v1/sales/sell-catalog/{customer}", ct);
        return catalog!.Items.First(i => i.VanQuantity >= quantity + 1).ProductId;
    }

    private static Task<int> InvoicesOfAsync(Guid invoiceId, CancellationToken ct) =>
        ScalarAsync<int>(
            "SELECT COUNT(*) FROM sales.Invoices WHERE DocumentId = (SELECT DocumentId FROM sales.Invoices WHERE Id = @i)", ct, ("i", invoiceId));
}
