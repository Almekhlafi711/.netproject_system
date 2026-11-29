using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// دورة حياة مستند في الأرشيف: إنشاء ← رفض ملف مزيّف ← إرفاق ← قفل ← منع التعديل المباشر
/// ← طلب تعديل ← منع مراجعة الطلب من صاحبه (BR-02) ← اعتماد من شخص آخر ← تجاوز المدير العام ← لا حذف.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ArchiveTests(SmartRepApiFactory factory)
{
    private sealed record Detail(Guid Id, string Title, string Status, int CurrentVersion, List<VersionItem> Versions, List<Attachment> Attachments, Request? PendingRequest);

    private sealed record VersionItem(int Version, string Reason, bool IsOverride);

    private sealed record Attachment(Guid Id, string FileName, string ContentType, string Sha256);

    private sealed record Request(Guid Id, bool CanReview);

    private static MultipartFormDataContent File(string name, byte[] bytes)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        return new MultipartFormDataContent { { content, "files", name } };
    }

    [Fact]
    public async Task FullLifecycle_WithGovernanceRules()
    {
        var ct = TestContext.Current.CancellationToken;
        var finance = await factory.CreateClientForAsync("finance");      // يؤرشف
        var salesManager = await factory.CreateClientForAsync("salesmgr"); // يراجع
        var gm = await factory.CreateClientForAsync("gm");                // يتجاوز

        // 1) إنشاء
        var created = await finance.PostAsJsonAsync("/api/v1/archive/records",
            new { title = "عقد توزيع مؤسسة الريان", documentType = "Contract", referenceNumber = "CTR-2026-014" }, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = await created.Content.ReadFromJsonAsync<Guid>(ct);

        // 2) ملف تنفيذي متنكر باسم PDF يُرفض من محتواه
        var fake = await finance.PostAsync($"/api/v1/archive/records/{id}/attachments", File("contract.pdf", [0x4D, 0x5A, 0x90, 0x00, 0x03]), ct);
        fake.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // 3) ملف PDF حقيقي يُقبل ويُحسب له SHA-256
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n% test document\n%%EOF");
        (await finance.PostAsync($"/api/v1/archive/records/{id}/attachments", File("contract.pdf", pdf), ct)).StatusCode
            .ShouldBe(HttpStatusCode.NoContent);

        // 4) القفل
        (await finance.PostAsync($"/api/v1/archive/records/{id}/lock", null, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // 5) بعد القفل: الإرفاق المباشر مرفوض بسبب واضح
        var afterLock = await finance.PostAsync($"/api/v1/archive/records/{id}/attachments", File("x.pdf", pdf), ct);
        afterLock.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        // 6) طلب تعديل
        var requested = await finance.PostAsJsonAsync($"/api/v1/archive/records/{id}/edit-requests",
            new { reason = "خطأ في اسم الطرف الثاني", proposedChange = "تصحيح الاسم", proposedTitle = "عقد توزيع مؤسسة الريان التجارية" }, ct);
        requested.EnsureSuccessStatusCode();
        var requestId = await requested.Content.ReadFromJsonAsync<Guid>(ct);

        // 7) مدير المبيعات يراجع ويعتمد (المالي لا يملك صلاحية المراجعة أصلاً)
        (await finance.PostAsJsonAsync($"/api/v1/archive/edit-requests/{requestId}/review", new { approve = true }, ct)).StatusCode
            .ShouldBe(HttpStatusCode.Forbidden);
        (await salesManager.PostAsJsonAsync($"/api/v1/archive/edit-requests/{requestId}/review", new { approve = true, note = "موافق" }, ct)).StatusCode
            .ShouldBe(HttpStatusCode.NoContent);

        var detail = await gm.GetFromJsonAsync<Detail>($"/api/v1/archive/records/{id}", ct);
        detail!.Title.ShouldBe("عقد توزيع مؤسسة الريان التجارية");
        detail.Status.ShouldBe("Locked");
        detail.Attachments.ShouldHaveSingleItem().Sha256.Length.ShouldBe(64);

        // 8) تجاوز المدير العام: سبب قصير مرفوض، والموثق يُنشئ نسخة مميزة
        (await gm.PostAsJsonAsync($"/api/v1/archive/records/{id}/override", new { reason = "قصير", impact = "x" }, ct)).StatusCode
            .ShouldBe(HttpStatusCode.BadRequest);
        (await gm.PostAsJsonAsync($"/api/v1/archive/records/{id}/override",
            new { reason = "قرار مجلس الإدارة رقم 7 بتعديل الأطراف", impact = "تغيير العنوان فقط، المحتوى كما هو", newTitle = "عقد توزيع (معدّل)" }, ct)).StatusCode
            .ShouldBe(HttpStatusCode.NoContent);

        detail = await gm.GetFromJsonAsync<Detail>($"/api/v1/archive/records/{id}", ct);
        detail!.CurrentVersion.ShouldBe(5); // إنشاء، إرفاق، قفل، تعديل معتمد، تجاوز
        detail.Versions.Count.ShouldBe(5);
        detail.Versions.First().IsOverride.ShouldBeTrue();

        // 9) لا يوجد حذف إطلاقاً
        var delete = await gm.DeleteAsync($"/api/v1/archive/records/{id}", ct);
        delete.StatusCode.ShouldBeOneOf(HttpStatusCode.MethodNotAllowed, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Requester_CannotReviewOwnRequest_BR02()
    {
        var ct = TestContext.Current.CancellationToken;

        // مدير المبيعات يملك صلاحيتي الأرشفة والمراجعة معاً، ومع ذلك لا يراجع طلبه
        var salesManager = await factory.CreateClientForAsync("salesmgr");
        var created = await salesManager.PostAsJsonAsync("/api/v1/archive/records",
            new { title = "محضر جرد", documentType = "InventoryReport", referenceNumber = "INV-77" }, ct);
        var id = await created.Content.ReadFromJsonAsync<Guid>(ct);
        await salesManager.PostAsync($"/api/v1/archive/records/{id}/lock", null, ct);

        var requested = await salesManager.PostAsJsonAsync($"/api/v1/archive/records/{id}/edit-requests",
            new { reason = "خطأ كمية", proposedChange = "تصحيح الكمية" }, ct);
        var requestId = await requested.Content.ReadFromJsonAsync<Guid>(ct);

        var review = await salesManager.PostAsJsonAsync($"/api/v1/archive/edit-requests/{requestId}/review", new { approve = true }, ct);
        review.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var problem = await review.Content.ReadFromJsonAsync<JsonElement>(ct);
        problem.GetProperty("code").GetString().ShouldBe("BR-02.CannotReviewOwnRequest");
    }
}
