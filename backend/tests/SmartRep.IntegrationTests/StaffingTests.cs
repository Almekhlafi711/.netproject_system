using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// توزيع المناديب على المشرفين (FR-01) وسريان الصلاحيات فعلياً (FR-35):
/// مدير المبيعات ينقل مندوباً فينتقل معه عملاؤه لنطاق مشرفه الجديد ويتغير نطاق توكنه فوراً؛
/// تكليف مشرف يُخرج سابقه ويحدّث الهيكل؛ وسحب صلاحية من دور يسري على أعضائه في الطلب التالي.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class StaffingTests(SmartRepApiFactory factory)
{
    private sealed record Member(Guid Id, string Name, int Customers);

    private sealed record Team(Guid Id, string Code, string Name, Member? Supervisor, List<Member> Reps);

    private sealed record Board(List<Team> Teams, List<Member> UnassignedReps, List<string> Warnings);

    private sealed record Change(string UserName, string Kind, string? FromTeam, string? ToTeam);

    private sealed record Page<T>(List<T> Items, int TotalCount);

    private sealed record CustomerItem(Guid Id, Guid? CurrentRepId);

    private sealed record TeamRow(Guid Id, string Code, string? SupervisorName, int RepsCount);

    private sealed record Profile(Guid Id, Guid? TeamId, List<string> Permissions);

    private sealed record Login(string AccessToken, Profile User);

    private sealed record Role(Guid Id, string Name, List<string> Permissions);

    [Fact]
    public async Task SalesManager_MovesRep_CustomersAndScopeFollow()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");

        // من لا يملك صلاحية التوزيع لا يرى اللوحة (المندوب، ومسؤول النظام: قرار تجاري لا تقني BR-03)
        (await (await factory.CreateClientForAsync("rep1")).GetAsync("/api/v1/staffing/board", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await (await factory.CreateClientForAsync("admin")).GetAsync("/api/v1/staffing/board", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var board = await manager.GetFromJsonAsync<Board>("/api/v1/staffing/board", ct);
        var north = board!.Teams.Single(t => t.Code == "TM-A");
        var south = board.Teams.Single(t => t.Code == "TM-B");
        north.Supervisor!.Name.ShouldContain("فهد");
        var rep = north.Reps.Single(r => r.Name == "أحمد الشامي");
        rep.Customers.ShouldBeGreaterThan(0);

        // قبل النقل: مشرف الشمال يرى عملاء المندوب، ومشرف الجنوب لا يراهم
        var sup1 = await factory.CreateClientForAsync("sup1");
        var sup2 = await factory.CreateClientForAsync("sup2");
        var visible = await RepCustomers(sup1, rep.Id, ct);
        visible.ShouldBeGreaterThanOrEqualTo(rep.Customers);
        (await RepCustomers(sup2, rep.Id, ct)).ShouldBe(0);

        var repClient = factory.CreateClient();
        var oldSession = await LoginAs(repClient, "rep1", ct);
        oldSession.User.TeamId.ShouldBe(north.Id);

        (await manager.PutAsJsonAsync($"/api/v1/staffing/reps/{rep.Id}/team", new { teamId = south.Id, reason = "موازنة العبء" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // التوكن القديم بنطاقه القديم يُرفض فوراً، والجلسة الجديدة تحمل الفريق الجديد
        repClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", oldSession.AccessToken);
        (await repClient.GetAsync("/api/v1/field/me/day", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await LoginAs(factory.CreateClient(), "rep1", ct)).User.TeamId.ShouldBe(south.Id);

        // العملاء يلحقون بالمندوب لنطاق مشرفه الجديد (حدث عبر الـ Outbox)
        await Eventually(async () => await RepCustomers(sup2, rep.Id, ct) == visible, ct);
        (await RepCustomers(sup1, rep.Id, ct)).ShouldBe(0);

        var after = await manager.GetFromJsonAsync<Board>("/api/v1/staffing/board", ct);
        after!.Teams.Single(t => t.Id == south.Id).Reps.ShouldContain(r => r.Id == rep.Id);
        var history = await manager.GetFromJsonAsync<List<Change>>("/api/v1/staffing/history", ct);
        history!.ShouldContain(c => c.UserName == "أحمد الشامي" && c.Kind == "Rep" && c.ToTeam == south.Name);

        // إعادة الوضع لبقية الاختبارات
        (await manager.PutAsJsonAsync($"/api/v1/staffing/reps/{rep.Id}/team", new { teamId = north.Id }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await Eventually(async () => await RepCustomers(sup1, rep.Id, ct) == visible, ct);
    }

    [Fact]
    public async Task AssigningSupervisor_MovesLeadership_AndUpdatesStructure()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");
        var board = await manager.GetFromJsonAsync<Board>("/api/v1/staffing/board", ct);
        var south = board!.Teams.Single(t => t.Code == "TM-B");
        var sup2Id = south.Supervisor!.Id;

        var created = await manager.PostAsJsonAsync("/api/v1/org/teams", new { branchId = await BranchOf(manager, ct), code = "TM-X", name = "فريق التوسع" }, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var teamX = await created.Content.ReadFromJsonAsync<Guid>(ct);

        // تكليف مشرف الجنوب بالفريق الجديد: يخرج من الجنوب (المشرف يقود فريقاً واحداً) ويظهر التحذير
        (await manager.PutAsJsonAsync($"/api/v1/staffing/teams/{teamX}/supervisor", new { supervisorId = sup2Id }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var moved = await manager.GetFromJsonAsync<Board>("/api/v1/staffing/board", ct);
        moved!.Teams.Single(t => t.Id == teamX).Supervisor!.Id.ShouldBe(sup2Id);
        moved.Teams.Single(t => t.Id == south.Id).Supervisor.ShouldBeNull();
        moved.Warnings.ShouldContain(w => w.Contains(south.Name));

        var teams = await manager.GetFromJsonAsync<Page<TeamRow>>("/api/v1/org/teams?pageSize=50", ct);
        teams!.Items.Single(t => t.Id == teamX).SupervisorName.ShouldNotBeNull();

        // لا يُوقَف فريق فيه أعضاء
        (await manager.PostAsync($"/api/v1/org/teams/{teamX}/deactivate", null, ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        // إعادة المشرف لفريقه ثم إيقاف الفريق الفارغ
        (await manager.PutAsJsonAsync($"/api/v1/staffing/teams/{south.Id}/supervisor", new { supervisorId = sup2Id }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await manager.PostAsync($"/api/v1/org/teams/{teamX}/deactivate", null, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var restored = await manager.GetFromJsonAsync<Board>("/api/v1/staffing/board", ct);
        restored!.Teams.Single(t => t.Id == south.Id).Supervisor!.Id.ShouldBe(sup2Id);
        restored.Teams.ShouldNotContain(t => t.Id == teamX);
    }

    [Fact]
    public async Task RevokingPermissionFromRole_TakesEffectOnNextRequest()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync("admin");
        var roles = await admin.GetFromJsonAsync<List<Role>>("/api/v1/identity/roles", ct);
        var supervisorRole = roles!.Single(r => r.Name == "FieldSupervisor");
        const string ProfitRead = "profitability.reports.read";
        supervisorRole.Permissions.ShouldContain(ProfitRead);

        var sup = factory.CreateClient();
        var session = await LoginAs(sup, "sup1", ct);
        sup.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        (await sup.GetAsync("/api/v1/profit/overview", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var revoked = supervisorRole.Permissions.Where(p => p != ProfitRead).ToList();
        (await admin.PutAsJsonAsync($"/api/v1/identity/roles/{supervisorRole.Id}/permissions", new { permissions = revoked }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        try
        {
            // التوكن القائم يُرفض فوراً، والجلسة المجددة لا تحمل الصلاحية المسحوبة فيُمنع
            (await sup.GetAsync("/api/v1/profit/overview", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            var renewed = await LoginAs(sup, "sup1", ct);
            renewed.User.Permissions.ShouldNotContain(ProfitRead);
            sup.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", renewed.AccessToken);
            (await sup.GetAsync("/api/v1/profit/overview", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
        finally
        {
            (await admin.PutAsJsonAsync($"/api/v1/identity/roles/{supervisorRole.Id}/permissions", new { permissions = supervisorRole.Permissions }, ct)).EnsureSuccessStatusCode();
        }

        // ومنحها من جديد يسري كذلك
        var again = await LoginAs(sup, "sup1", ct);
        again.User.Permissions.ShouldContain(ProfitRead);
    }

    private static async Task<int> RepCustomers(HttpClient client, Guid repId, CancellationToken ct) =>
        (await client.GetFromJsonAsync<Page<CustomerItem>>($"/api/v1/crm/customers?pageSize=200&repId={repId}", ct))!.TotalCount;

    private static async Task<Login> LoginAs(HttpClient client, string userName, CancellationToken ct)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            userName, password = SmartRepApiFactory.Password, deviceId = "test-device", deviceName = "Integration Test", platform = "android",
        }, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Login>(ct))!;
    }

    private static async Task<Guid> BranchOf(HttpClient manager, CancellationToken ct) =>
        (await manager.GetFromJsonAsync<Page<TeamRowWithBranch>>("/api/v1/org/teams?pageSize=5", ct))!.Items[0].BranchId;

    private sealed record TeamRowWithBranch(Guid BranchId);

    private static async Task Eventually(Func<Task<bool>> condition, CancellationToken ct)
    {
        for (var i = 0; i < 60; i++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(500, ct);
        }

        throw new TimeoutException("لم يتحقق الشرط خلال 30 ثانية.");
    }
}
