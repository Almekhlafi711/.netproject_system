extern alias simulator;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SmartRep.Integration.Application.Sync;
using SmartRep.IntegrationTests.Infrastructure;
using ErpChange = simulator::SmartRep.CompanySimulator.Systems.Sales.SalespersonChange;

namespace SmartRep.IntegrationTests;

/// <summary>
/// الوحدة 2 (ADR-0007): مندوبو المبيعات من مجال المبيعات في الـ ERP المحاكي، وحساب المندوب مربوط بأحدهم (D1)، وفرعه
/// يتبع الـ ERP فوراً أو بعد إغلاق رحلته المفتوحة (D2)، وإيقافه هناك يعطّل الحساب فوراً (D3). كل اختبار ينشئ مندوبه في
/// المحاكي فلا يمس حسابات العرض.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class SalespersonTests(SmartRepApiFactory factory)
{
    private const string RepPassword = "Rep-Passw0rd-2026";

    private sealed record Page<T>(List<T> Items, int TotalCount);

    private sealed record SalespersonItem(Guid Id, string Code, string Name, Guid BranchId, string? BranchName, bool IsActive, Guid? UserId, string? UserName);

    private sealed record UserRow(Guid Id, string UserName, string FullName, Guid? BranchId, Guid? TeamId, bool IsActive);

    private sealed record TeamRow(Guid Id, Guid BranchId, string Code);

    private sealed record Alert(string Kind, string Title);

    private sealed record Feed(int Unread, List<Alert> Items);

    [Fact]
    public async Task SalespersonsComeFromTheErp_AndDemoRepsAreLinked()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);

        var all = (await admin.GetFromJsonAsync<Page<SalespersonItem>>("/api/v1/identity/salespersons?pageSize=200", ct))!.Items;
        foreach (var (code, user) in new[] { ("S-01", "rep1"), ("S-02", "rep2"), ("S-03", "rep3"), ("S-04", "rep4") })
        {
            all.ShouldContain(s => s.Code == code && s.UserName == user);
        }

        var aden = all.Single(s => s.Code == "S-05");
        (aden.BranchName, aden.UserId).ShouldBe(("فرع عدن", null));
        (await admin.GetFromJsonAsync<Page<SalespersonItem>>("/api/v1/identity/salespersons?linked=false&pageSize=200", ct))!
            .Items.ShouldAllBe(s => s.UserId == null);
    }

    [Fact]
    public async Task RepAccount_ComesOnlyFromAnErpSalesperson_AndTakesItsBranchAndName_D1()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (salespersonId, code) = await NewSalespersonAsync(admin, "ADN", ct);
        var adenTeam = await TeamAsync("TM-ADN", ct);
        var hq = await TeamAsync("TM-A", ct);

        await ShouldFail(CreateRep(admin, null, adenTeam.Id, null, ct), HttpStatusCode.BadRequest, "Identity.SalespersonRequired", ct);
        await ShouldFail(
            admin.PostAsJsonAsync("/api/v1/identity/users", new { userName = Unique("fin"), fullName = "مالي", temporaryPassword = SmartRepApiFactory.Password, roles = new[] { "FinanceManager" }, scopeLevel = "Company", salespersonId }, ct),
            HttpStatusCode.BadRequest, "Identity.SalespersonOnlyForReps", ct);
        await ShouldFail(CreateRep(admin, salespersonId, hq.Id, hq.BranchId, ct), HttpStatusCode.UnprocessableEntity, "Identity.RepBranchFollowsErp", ct);

        var created = await CreateRep(admin, salespersonId, adenTeam.Id, null, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(ct));
        var userId = await created.Content.ReadFromJsonAsync<Guid>(ct);
        var user = await UserAsync(admin, userId, ct);
        (user.BranchId, user.FullName).ShouldBe((adenTeam.BranchId, $"مندوب {code}"));

        await ShouldFail(CreateRep(admin, salespersonId, adenTeam.Id, null, ct), HttpStatusCode.Conflict, "Identity.SalespersonAlreadyLinked", ct);
        await ShouldFail(
            admin.PutAsJsonAsync($"/api/v1/identity/users/{userId}/access", new { roles = new[] { "SalesRep" }, scopeLevel = "Own", branchId = hq.BranchId, teamId = hq.Id }, ct),
            HttpStatusCode.UnprocessableEntity, "Identity.RepBranchFollowsErp", ct);
    }

    [Fact]
    public async Task ErpMovesRep_AccountFollowsAfterTheOpenTripCloses_DocumentsKeepTheirBranch_D2()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (salespersonId, code) = await NewSalespersonAsync(admin, "HQ", ct);

        // فريق خاص بالاختبار، فلا تدخل تكاليف رحلته في تقارير فرق العرض
        var manager = await factory.CreateClientForAsync("salesmgr");
        var hq = await TeamAsync("TM-A", ct);
        var teamCreated = await manager.PostAsJsonAsync("/api/v1/org/teams", new { branchId = hq.BranchId, territoryId = (Guid?)null, code = $"TM-T{Random.Shared.Next(100, 999)}", name = "فريق اختبار النقل" }, ct);
        teamCreated.StatusCode.ShouldBe(HttpStatusCode.Created, await teamCreated.Content.ReadAsStringAsync(ct));
        var team = new TeamRow(await teamCreated.Content.ReadFromJsonAsync<Guid>(ct), hq.BranchId, "TM-T");

        var created = await CreateRep(admin, salespersonId, team.Id, null, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(ct));
        var userId = await created.Content.ReadFromJsonAsync<Guid>(ct);
        var rep = await RepClientAsync(admin, userId, ct);

        // رحلة مفتوحة، ثم ينقله الـ ERP إلى عدن: لا يسري النقل أثناءها
        (await rep.PostAsJsonAsync("/api/v1/field/me/trip/start", new { position = (object?)null }, ct)).IsSuccessStatusCode.ShouldBeTrue();
        factory.Simulator.Sales.Change(code, new ErpChange(null, "ADN", null)).ShouldNotBeNull();
        await ErpSync.RunAsync(factory, SyncFeedCatalog.Names.Salespersons, ct);
        (await UserAsync(admin, userId, ct)).BranchId.ShouldBe(team.BranchId);

        // إغلاق الرحلة: يسري النقل (من حدث الإغلاق)، ويخرج من فريقه القديم
        (await rep.PostAsJsonAsync("/api/v1/field/me/trip/close", new { position = (object?)null }, ct)).IsSuccessStatusCode.ShouldBeTrue();
        var aden = await TeamAsync("TM-ADN", ct);
        await ErpSync.Eventually(async () => (await UserAsync(admin, userId, ct)) is { TeamId: null } moved && moved.BranchId == aden.BranchId, ct);

        // مدير مبيعات الفرع السابق يُنبَّه
        await ErpSync.Eventually(async () => (await manager.GetFromJsonAsync<Feed>("/api/v1/notify/alerts", ct))!
            .Items.Any(a => a.Kind == "identity.rep-branch-moved" && a.Title.Contains($"مندوب {code}", StringComparison.Ordinal)), ct);
    }

    [Fact]
    public async Task ErpDeactivatesRep_AccountIsDisabledAtOnce_AndTheSupervisorIsAlerted_D3()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (salespersonId, code) = await NewSalespersonAsync(admin, "HQ", ct);
        var team = await TeamAsync("TM-B", ct);
        var created = await CreateRep(admin, salespersonId, team.Id, null, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(ct));
        var userId = await created.Content.ReadFromJsonAsync<Guid>(ct);
        var rep = await RepClientAsync(admin, userId, ct);
        (await rep.GetAsync("/api/v1/auth/me", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        factory.Simulator.Sales.Change(code, new ErpChange(null, null, false)).ShouldNotBeNull();
        (await ErpSync.RunAsync(factory, SyncFeedCatalog.Names.Salespersons, ct))!.Deactivated.ShouldBe(1);

        // التوكن القائم مرفوض، والدخول من جديد مرفوض
        (await rep.GetAsync("/api/v1/auth/me", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var login = await factory.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new
        {
            userName = (await UserAsync(admin, userId, ct)).UserName, password = RepPassword, deviceId = "d3", deviceName = "t", platform = "android",
        }, ct);
        login.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        JsonDocument.Parse(await login.Content.ReadAsStringAsync(ct)).RootElement.GetProperty("code").GetString().ShouldBe("Auth.AccountDisabled");

        // مشرف فريقه (sup2 لفريق الجنوب) يُنبَّه
        var supervisor = await factory.CreateClientForAsync("sup2");
        await ErpSync.Eventually(async () => (await supervisor.GetFromJsonAsync<Feed>("/api/v1/notify/alerts", ct))!
            .Items.Any(a => a.Kind == "identity.rep-deactivated" && a.Title.Contains(code, StringComparison.Ordinal)), ct);
    }

    // ---------------------------------------------------------------------------

    private static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..16];

    private async Task<(Guid Id, string Code)> NewSalespersonAsync(HttpClient admin, string branchCode, CancellationToken ct)
    {
        var code = $"T-{Random.Shared.Next(10000, 99999)}";
        factory.Simulator.Sales.Change(code, new ErpChange($"مندوب {code}", branchCode, true)).ShouldNotBeNull();
        await ErpSync.RunAsync(factory, SyncFeedCatalog.Names.Salespersons, ct);
        var item = (await admin.GetFromJsonAsync<Page<SalespersonItem>>($"/api/v1/identity/salespersons?search={code}", ct))!.Items.ShouldHaveSingleItem();
        return (item.Id, code);
    }

    private static Task<HttpResponseMessage> CreateRep(HttpClient admin, Guid? salespersonId, Guid teamId, Guid? branchId, CancellationToken ct) =>
        admin.PostAsJsonAsync("/api/v1/identity/users", new
        {
            userName = Unique("rep"), fullName = "يُستبدل باسم الـ ERP", temporaryPassword = SmartRepApiFactory.Password,
            roles = new[] { "SalesRep" }, scopeLevel = "Own", branchId, teamId, salespersonId,
        }, ct);

    private async Task<TeamRow> TeamAsync(string code, CancellationToken ct)
    {
        var gm = await factory.CreateClientForAsync("gm");
        return (await gm.GetFromJsonAsync<Page<TeamRow>>("/api/v1/org/teams?pageSize=100", ct))!.Items.Single(t => t.Code == code);
    }

    private static async Task<UserRow> UserAsync(HttpClient admin, Guid userId, CancellationToken ct) =>
        (await admin.GetFromJsonAsync<Page<UserRow>>("/api/v1/identity/users?pageSize=200", ct))!.Items.Single(u => u.Id == userId);

    /// <summary>دخول المندوب الجديد بعد تغيير كلمته المؤقتة (يفرضه الخادم).</summary>
    private async Task<HttpClient> RepClientAsync(HttpClient admin, Guid userId, CancellationToken ct)
    {
        var userName = (await UserAsync(admin, userId, ct)).UserName;
        var client = factory.CreateClient();
        var first = await SmartRepApiFactory.LoginAsync(client, userName, SmartRepApiFactory.Password, "android", $"rep-{userName}");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", first.AccessToken);
        (await client.PostAsJsonAsync("/api/v1/auth/change-password", new { currentPassword = SmartRepApiFactory.Password, newPassword = RepPassword }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var session = await SmartRepApiFactory.LoginAsync(client, userName, RepPassword, "android", $"rep-{userName}");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return client;
    }

    private static async Task ShouldFail(Task<HttpResponseMessage> request, HttpStatusCode status, string code, CancellationToken ct)
    {
        using var response = await request;
        var body = await response.Content.ReadAsStringAsync(ct);
        response.StatusCode.ShouldBe(status, body);
        JsonDocument.Parse(body).RootElement.GetProperty("code").GetString().ShouldBe(code);
    }
}
