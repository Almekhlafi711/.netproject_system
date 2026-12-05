using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Access;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests.Security;

/// <summary>
/// الصلاحيات الإضافية (ADR-0006): صلاحيات الوظيفة الأساسية ثابتة، ومسؤول النظام أو المدير العام يمنح موظفاً بعينه
/// صلاحية إضافية بسبب ومدة اختيارية. تُفحص هنا القيود الأربعة، والسريان الفوري للمنح والسحب، وسقوط المنتهية في لحظتها.
/// كل اختبار ينشئ موظفيه، فلا يمس صلاحيات المستخدمين التجريبيين التي تعتمد عليها مصفوفة الصلاحيات ومسح التفويض.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PermissionGrantTests(SmartRepApiFactory factory)
{
    private const string PlansRead = Permissions.Planning.Read;

    private sealed record Session(string AccessToken, DateTime AccessTokenExpiresAtUtc, UserInfo User);

    private sealed record GrantItem(Guid Id, Guid UserId, string Permission, string Reason, string GrantedByName, DateTime? ExpiresAtUtc, string Status, string? RevokeReason);

    private sealed record UserPermissions(
        Guid UserId, List<string> Roles, List<string> Basic, List<GrantItem> Additional, List<string> Effective, List<string> Grantable);

    private sealed record Page<T>(List<T> Items, int TotalCount);

    private sealed record UserRow(Guid Id, string UserName);

    [Fact]
    public async Task GrantAndRevoke_TakeEffectImmediately_AndAreRecordedWithReason()
    {
        var ct = TestContext.Current.CancellationToken;
        var gm = await factory.CreateClientForAsync("gm");
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (employeeId, userName) = await CreateEmployeeAsync(admin, Roles.FinanceManager, ct);

        var employee = factory.CreateClient();
        var before = await LoginAsync(employee, userName, ct);
        before.User.Permissions.ShouldNotContain(PlansRead);
        (await employee.GetAsync("/api/v1/planning/plans", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // المدير العام يمنح، فيُرفض التوكن القائم فوراً، والجلسة المجددة تحمل الصلاحية وتفتح النقطة
        var grantId = await GrantAsync(gm, employeeId, PlansRead, "تغطية إجازة مدير المبيعات أسبوعين", null, ct);
        (await employee.GetAsync("/api/v1/planning/plans", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var granted = await LoginAsync(employee, userName, ct);
        granted.User.Permissions.ShouldContain(PlansRead);
        (await employee.GetAsync("/api/v1/planning/plans", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await employee.GetFromJsonAsync<UserInfo>("/api/v1/auth/me", ct))!.Permissions.ShouldContain(PlansRead);

        // التفصيل: الأساسية من الوظيفة بلا تغيير، والإضافية بسببها ومانحها
        var detail = (await admin.GetFromJsonAsync<UserPermissions>($"/api/v1/identity/users/{employeeId}/permissions", ct))!;
        detail.Basic.Order(StringComparer.Ordinal).ShouldBe(Permissions.DefaultRolePermissions[Roles.FinanceManager].Order(StringComparer.Ordinal));
        var item = detail.Additional.ShouldHaveSingleItem();
        (item.Id, item.Permission, item.Reason, item.Status).ShouldBe((grantId, PlansRead, "تغطية إجازة مدير المبيعات أسبوعين", "Active"));
        detail.Effective.ShouldContain(PlansRead);
        detail.Grantable.ShouldNotContain(PlansRead);

        // مسؤول النظام يسحب بسبب، فيسري فوراً كذلك
        (await admin.PostAsJsonAsync($"/api/v1/identity/permission-grants/{grantId}/revoke", new { reason = "انتهت الإجازة" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await employee.GetAsync("/api/v1/planning/plans", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await LoginAsync(employee, userName, ct)).User.Permissions.ShouldNotContain(PlansRead);
        (await employee.GetAsync("/api/v1/planning/plans", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // السحب مرة ثانية مرفوض، والسجل يبقى بحالته وسببه
        await ShouldFail(admin.PostAsJsonAsync($"/api/v1/identity/permission-grants/{grantId}/revoke", new { reason = "تكرار السحب" }, ct),
            HttpStatusCode.UnprocessableEntity, "Identity.GrantNotActive", ct);
        var history = (await gm.GetFromJsonAsync<Page<GrantItem>>($"/api/v1/identity/permission-grants?userId={employeeId}", ct))!;
        var revoked = history.Items.ShouldHaveSingleItem();
        (revoked.Status, revoked.RevokeReason).ShouldBe(("Revoked", "انتهت الإجازة"));
    }

    [Fact]
    public async Task ProfitabilityGrantedAlone_StaysClosed_UntilCostReadIsGrantedToo()
    {
        // F3.13: تقارير الربحية مبنية على التكلفة، فمن مُنح قراءتها وحدها لا يرى الهامش من بابها
        var ct = TestContext.Current.CancellationToken;
        var gm = await factory.CreateClientForAsync("gm");
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (employeeId, userName) = await CreateEmployeeAsync(admin, Roles.SalesRep, ct);

        await GrantAsync(gm, employeeId, Permissions.Profitability.Read, "مراجعة ربحية منطقته لشهر واحد", null, ct);
        var employee = factory.CreateClient();
        (await LoginAsync(employee, userName, ct)).User.Permissions.ShouldContain(Permissions.Profitability.Read);
        (await employee.GetAsync("/api/v1/profit/overview", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        await GrantAsync(gm, employeeId, Permissions.Catalog.CostRead, "يحتاج التكلفة ليقرأ الربحية", null, ct);
        await LoginAsync(employee, userName, ct);
        (await employee.GetAsync("/api/v1/profit/overview", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Grants_RespectTheFourConstraints_AndInputRules()
    {
        var ct = TestContext.Current.CancellationToken;
        var gm = await factory.CreateClientForAsync("gm");
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (financeId, _) = await CreateEmployeeAsync(admin, Roles.FinanceManager, ct);
        var gmId = await UserIdAsync(admin, "gm", ct);
        var itAdminId = await UserIdAsync(admin, "itadmin", ct);
        var repId = await UserIdAsync(admin, "rep1", ct);

        // 1) لا يمنح أحد نفسه
        await ShouldFail(PostGrant(gm, gmId, PlansRead, "منح للنفس", null, ct), HttpStatusCode.UnprocessableEntity, "Identity.SelfGrant", ct);

        // 2) صلاحيات التحكم في الوصول لا تُمنح إضافياً
        foreach (var permission in Permissions.NonGrantable)
        {
            await ShouldFail(PostGrant(admin, financeId, permission, "محاولة توسيع الوصول", null, ct), HttpStatusCode.UnprocessableEntity, "Identity.NotGrantable", ct);
        }

        // 3) BR-03: لا صلاحية تجارية لمسؤول التقنية
        await ShouldFail(PostGrant(gm, itAdminId, Permissions.Sales.InvoiceCreate, "مساعدة في الفوترة", null, ct),
            HttpStatusCode.UnprocessableEntity, "BR-03.CommercialGrantForAdmin", ct);

        // 4) FR-35: لا تجتمع متعارضتان، مع الأساسية (المندوب يصدر الفواتير) ومع الإضافية (المالي يعتمد)
        await ShouldFail(PostGrant(gm, repId, Permissions.Governance.ApprovalsDecide, "اعتماد مؤقت", null, ct),
            HttpStatusCode.UnprocessableEntity, "FR-35.ConflictingPermissions", ct);
        await ShouldFail(PostGrant(gm, financeId, Permissions.Sales.InvoiceCreate, "فوترة مؤقتة", null, ct),
            HttpStatusCode.UnprocessableEntity, "FR-35.ConflictingPermissions", ct);

        // والزوجان من مراجعة F1.11 (BR-02): حامل العهدة لا يسوّيها، والبائع لا يصدر إشعاراً دائناً
        await ShouldFail(PostGrant(gm, repId, Permissions.Field.CustodyManage, "تسوية عهد الفريق مؤقتاً", null, ct),
            HttpStatusCode.UnprocessableEntity, "FR-35.ConflictingPermissions", ct);
        await ShouldFail(PostGrant(gm, repId, Permissions.Sales.CreditNoteIssue, "إشعارات دائنة مؤقتة", null, ct),
            HttpStatusCode.UnprocessableEntity, "FR-35.ConflictingPermissions", ct);
        var forRep = (await gm.GetFromJsonAsync<UserPermissions>($"/api/v1/identity/users/{repId}/permissions", ct))!;
        forRep.Grantable.ShouldNotContain(Permissions.Field.CustodyManage);
        forRep.Grantable.ShouldNotContain(Permissions.Sales.CreditNoteIssue);

        // صلاحية ضمن الوظيفة أصلاً، أو مكررة، أو غير معروفة، أو بلا سبب، أو بمدة منتهية
        await ShouldFail(PostGrant(gm, financeId, Permissions.Catalog.Read, "موجودة أصلاً", null, ct), HttpStatusCode.UnprocessableEntity, "Identity.AlreadyInRole", ct);
        await GrantAsync(gm, financeId, PlansRead, "متابعة خطط السير لتقدير المصروفات", null, ct);
        await ShouldFail(PostGrant(admin, financeId, PlansRead, "مكررة من مانح آخر", null, ct), HttpStatusCode.Conflict, "Identity.AlreadyGranted", ct);
        await ShouldFail(PostGrant(gm, financeId, "made.up.permission", "صلاحية مختلقة", null, ct), HttpStatusCode.BadRequest, "Identity.UnknownPermission", ct);
        (await PostGrant(gm, financeId, Permissions.Planning.TargetsManage, "  ", null, ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PostGrant(gm, financeId, Permissions.Planning.TargetsManage, "قصير", null, ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await ShouldFail(PostGrant(gm, financeId, Permissions.Planning.TargetsManage, "مدة في الماضي", DateTime.UtcNow.AddMinutes(-1), ct),
            HttpStatusCode.BadRequest, "Identity.GrantExpiryInPast", ct);

        // ما يُعرض قابلاً للمنح يطابق القيود: لا تحكم في الوصول، ولا ما في الوظيفة أو الممنوح، ولا ما يعارضهما
        var options = (await gm.GetFromJsonAsync<UserPermissions>($"/api/v1/identity/users/{financeId}/permissions", ct))!;
        options.Grantable.ShouldNotBeEmpty();
        options.Grantable.ShouldNotContain(p => Permissions.NonGrantable.Contains(p));
        options.Grantable.ShouldNotContain(p => options.Effective.Contains(p));
        options.Grantable.ShouldNotContain(Permissions.Sales.InvoiceCreate);
        var forItAdmin = (await gm.GetFromJsonAsync<UserPermissions>($"/api/v1/identity/users/{itAdminId}/permissions", ct))!;
        forItAdmin.Grantable.ShouldNotContain(p => Permissions.IsCommercial(p));
        var forSelf = (await gm.GetFromJsonAsync<UserPermissions>($"/api/v1/identity/users/{gmId}/permissions", ct))!;
        forSelf.Grantable.ShouldBeEmpty();

        // تغيير الوظيفة لا يلتف على القيود: صلاحية تجارية إضافية سارية تمنع تحويله مسؤولاً تقنياً
        await ShouldFail(
            admin.PutAsJsonAsync($"/api/v1/identity/users/{financeId}/access", new { roles = new[] { Roles.ItAdmin }, scopeLevel = "None" }, ct),
            HttpStatusCode.UnprocessableEntity, "Identity.GrantsConflictWithRoles", ct);
    }

    [Fact]
    public async Task ExpiringGrant_CapsTheSession_AndLapsesOnTime()
    {
        var ct = TestContext.Current.CancellationToken;
        var gm = await factory.CreateClientForAsync("gm");
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (employeeId, userName) = await CreateEmployeeAsync(admin, Roles.FinanceManager, ct);

        // مدة قصيرة: التوكن لا يتجاوز نهايتها، فلا تبقى الصلاحية في جلسة بعد انتهائها
        var expiresAt = DateTime.UtcNow.AddSeconds(4);
        await GrantAsync(gm, employeeId, PlansRead, "مهمة قصيرة لاختبار المدة", expiresAt, ct);
        await GrantAsync(gm, employeeId, Permissions.Planning.TargetsManage, "مهمة قصيرة ثانية", expiresAt, ct);
        var employee = factory.CreateClient();
        var session = await LoginAsync(employee, userName, ct);
        session.User.Permissions.ShouldContain(PlansRead);
        session.AccessTokenExpiresAtUtc.ShouldBeLessThanOrEqualTo(expiresAt.AddSeconds(1));
        (await employee.GetAsync("/api/v1/planning/plans", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        await Task.Delay(TimeSpan.FromSeconds(5), ct);

        // سقطت في لحظتها قبل أن تسجلها المهمة الدورية: التوكن القائم يُرفض رغم سماحية اختلاف الساعات،
        // والجلسة الجديدة بلا الصلاحية
        (await employee.GetAsync("/api/v1/planning/plans", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await LoginAsync(employee, userName, ct)).User.Permissions.ShouldNotContain(PlansRead);
        (await employee.GetAsync("/api/v1/planning/plans", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var expired = (await gm.GetFromJsonAsync<Page<GrantItem>>($"/api/v1/identity/permission-grants?userId={employeeId}&status=Expired", ct))!;
        expired.Items.Count.ShouldBe(2);
        (await gm.GetFromJsonAsync<Page<GrantItem>>($"/api/v1/identity/permission-grants?userId={employeeId}&status=Active", ct))!.TotalCount.ShouldBe(0);

        // حالة غير معروفة تُرفض بسببها (كانت تُتجاهل فيعود السجل كله: مُحقِّق الاستعلام لم يكن يعمل قبل F1.5)
        (await gm.GetAsync($"/api/v1/identity/permission-grants?userId={employeeId}&status=Bogus", ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // إعادة المنح بعد الانتهاء سجل جديد (والقديم يُسجَّل منتهياً)، والمهمة الدورية تسجل الباقي
        await GrantAsync(gm, employeeId, PlansRead, "تجديد المهمة بعد انتهائها", null, ct);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var job = scope.ServiceProvider.GetRequiredService<ICommandHandler<ExpirePermissionGrantsCommand, int>>();
            (await job.Handle(new ExpirePermissionGrantsCommand(), ct)).Value.ShouldBeGreaterThanOrEqualTo(1);
        }

        var all = (await gm.GetFromJsonAsync<Page<GrantItem>>($"/api/v1/identity/permission-grants?userId={employeeId}", ct))!.Items;
        all.Count(g => g.Status == "Expired").ShouldBe(2);
        all.Single(g => g.Status == "Active").Permission.ShouldBe(PlansRead);
        (await LoginAsync(employee, userName, ct)).User.Permissions.ShouldContain(PlansRead);
    }

    // ---------------------------------------------------------------------------

    private static Task<HttpResponseMessage> PostGrant(HttpClient client, Guid userId, string permission, string reason, DateTime? expiresAtUtc, CancellationToken ct) =>
        client.PostAsJsonAsync($"/api/v1/identity/users/{userId}/permission-grants", new { permission, reason, expiresAtUtc }, ct);

    private static async Task<Guid> GrantAsync(HttpClient client, Guid userId, string permission, string reason, DateTime? expiresAtUtc, CancellationToken ct)
    {
        var response = await PostGrant(client, userId, permission, reason, expiresAtUtc, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(ct));
        return (await response.Content.ReadFromJsonAsync<Guid>(ct))!;
    }

    private static async Task ShouldFail(Task<HttpResponseMessage> request, HttpStatusCode status, string code, CancellationToken ct)
    {
        using var response = await request;
        var body = await response.Content.ReadAsStringAsync(ct);
        response.StatusCode.ShouldBe(status, body);
        JsonDocument.Parse(body).RootElement.GetProperty("code").GetString().ShouldBe(code);
    }

    private static async Task<(Guid Id, string UserName)> CreateEmployeeAsync(HttpClient admin, string role, CancellationToken ct)
    {
        var userName = $"grant-{Guid.NewGuid():N}"[..20];
        var response = await admin.PostAsJsonAsync("/api/v1/identity/users", new
        {
            userName,
            fullName = "موظف اختبار الصلاحيات الإضافية",
            temporaryPassword = SmartRepApiFactory.Password,
            roles = new[] { role },
            scopeLevel = "Company",
        }, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(ct));
        return ((await response.Content.ReadFromJsonAsync<Guid>(ct))!, userName);
    }

    private static async Task<Guid> UserIdAsync(HttpClient admin, string userName, CancellationToken ct) =>
        (await admin.GetFromJsonAsync<Page<UserRow>>($"/api/v1/identity/users?search={userName}&pageSize=50", ct))!
            .Items.Single(u => u.UserName == userName).Id;

    private static async Task<Session> LoginAsync(HttpClient client, string userName, CancellationToken ct)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            userName, password = SmartRepApiFactory.Password, deviceId = "grant-tests", deviceName = "Integration Test", platform = "android",
        }, ct);
        response.EnsureSuccessStatusCode();
        var session = (await response.Content.ReadFromJsonAsync<Session>(ct))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return session;
    }
}
