using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// السلسلة الكاملة لوحدة الهيكل التنظيمي: الصلاحيات (403)، التحقق (400)، الإنشاء (201)،
/// سجل التدقيق (FR-37)، ونطاق البيانات (FR-36).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class OrganizationTests(SmartRepApiFactory factory)
{
    private sealed record Page<T>(IReadOnlyList<T> Items, int TotalCount);

    private sealed record BranchItem(Guid Id, string Code, string Name);

    private sealed record AuditItem(string Action, string EntityType, string EntityId, string? NewValues);

    [Fact]
    public async Task UserWithoutPermission_Gets403()
    {
        // مسؤول التقنية لا يملك صلاحية عرض الهيكل التنظيمي
        var client = await factory.CreateClientForAsync("itadmin");

        var response = await client.GetAsync("/api/v1/org/branches", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CreateBranch_InvalidCode_Returns400WithFieldErrors()
    {
        var client = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);

        var response = await client.PostAsJsonAsync("/api/v1/org/branches", new { code = "فرع خطأ!", name = "" }, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        problem.GetProperty("errors").TryGetProperty("Code", out _).ShouldBeTrue();
        problem.GetProperty("errors").TryGetProperty("Name", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task CreateBranch_IsAudited_AndHiddenFromOtherBranchScope()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var code = $"T{Random.Shared.Next(1000, 9999)}";

        // 1) الإنشاء
        var created = await admin.PostAsJsonAsync("/api/v1/org/branches", new { code, name = "فرع الاختبار", city = "عدن" }, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var branchId = await created.Content.ReadFromJsonAsync<Guid>(ct);

        // 2) تكرار الرمز مرفوض بـ 409
        var duplicate = await admin.PostAsJsonAsync("/api/v1/org/branches", new { code, name = "مكرر" }, ct);
        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // 3) سجل التدقيق يحوي عملية الإضافة باسم الفرع
        var audit = await admin.GetFromJsonAsync<Page<AuditItem>>(
            $"/api/v1/gov/audit-logs?entityType=Branch&entityId={branchId}", ct);
        var entry = audit!.Items.ShouldHaveSingleItem();
        entry.Action.ShouldBe("Insert");
        entry.NewValues!.ShouldContain("فرع الاختبار");

        // 4) نطاق البيانات: مدير مبيعات فرع HQ لا يرى الفرع الجديد، ولا يستطيع فتحه بمعرّفه
        var salesManager = await factory.CreateClientForAsync("salesmgr");
        var visible = await salesManager.GetFromJsonAsync<Page<BranchItem>>("/api/v1/org/branches?pageSize=200", ct);
        visible!.Items.ShouldAllBe(b => b.Code == "HQ");

        var direct = await salesManager.GetAsync($"/api/v1/org/branches/{branchId}", ct);
        direct.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
