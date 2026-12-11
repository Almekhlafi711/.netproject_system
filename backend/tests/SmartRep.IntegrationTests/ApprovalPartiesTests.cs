using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions.Events;
using SmartRep.Application.Abstractions.Security;
using SmartRep.IntegrationTests.Infrastructure;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.IntegrationTests;

/// <summary>
/// الاعتماد المستقل في المحرك (D5.8، BR-02) على SQL Server: أطراف الواقعة لا يقررون فيها ولا تصلهم في «بانتظار قراري»؛
/// وفرق الاستلام يعتمده من مُنح «اعتماد تسوية الفروق» (مدير المبيعات والمدير العام بدوريهما، والمشرف بتفويض فردي
/// ADR-0006)؛ وإن لم يوجد معتمد مستقل في مستوى بدأ الطلب من أعلى منه، ويبقى معلّقاً حتى يقرر مستقل.
/// الطلب يُفتح من حدثه كما يفتحه الـ Outbox (معالج الحدث نفسه)، فلا يعتمد الاختبار على وحدة المخزون.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ApprovalPartiesTests(SmartRepApiFactory factory)
{
    private sealed record Card(Guid Id, string Type, Guid SourceId, int CurrentLevel, string Status, bool CanDecide, List<Step> Steps);

    private sealed record Step(string Action, int Level, string ActorName, string? Note);

    private sealed record Page(List<Card> Items, int TotalCount);

    private sealed record Decision(string Status, bool Final);

    private sealed record TeamRow(Guid Id, Guid BranchId, bool IsActive);

    private sealed record Teams(List<TeamRow> Items);

    [Fact]
    public async Task ASalesManager_WhoIsAParty_CannotDecide_AndTheRequestRisesToAnIndependentApprover()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");
        var gm = await factory.CreateClientForAsync("gm");
        var me = await MeAsync(manager, ct);
        var sourceId = Guid.NewGuid();

        await OpenAsync(sourceId, me.CompanyId!.Value, me.BranchId!.Value, null, await UserIdAsync("store1", ct), [me.Id], ct);

        // لا مشرف يملك الاعتماد بدوره، ومدير المبيعات طرف: يبدأ الطلب في الإدارة العليا، بخطوة ظاهرة
        var request = await RequestAsync(gm, sourceId, ct);
        request.CurrentLevel.ShouldBe(3);
        request.Steps.ShouldContain(s => s.Action == "Escalated" && s.Note != null && s.Note.Contains("لا معتمد مستقل"));

        // الطرف: لا يراه بانتظار قراره، ولا يقرر فيه
        (await PendingAsync(manager, ct)).ShouldNotContain(c => c.SourceId == sourceId);
        var refused = await manager.PostAsJsonAsync($"/api/v1/gov/approvals/{request.Id}/decide", new { decision = "Approve", note = (string?)null }, ct);
        refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await refused.Content.ReadAsStringAsync(ct)).ShouldContain("BR-02.PartyApproval");

        // المستقل يقرر
        request.CanDecide.ShouldBeTrue();
        var decided = await gm.PostAsJsonAsync($"/api/v1/gov/approvals/{request.Id}/decide", new { decision = "Approve", note = (string?)null }, ct);
        decided.StatusCode.ShouldBe(HttpStatusCode.OK, await decided.Content.ReadAsStringAsync(ct));
        (await decided.Content.ReadFromJsonAsync<Decision>(ct))!.Status.ShouldBe("Approved");
    }

    [Fact]
    public async Task WithoutAParty_TheRequestStartsAtTheSalesManager_BecauseNoSupervisorHoldsThePermissionByRole()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");
        var supervisor = await factory.CreateClientForAsync("sup1");
        var me = await MeAsync(manager, ct);
        var sup = await MeAsync(supervisor, ct);
        var sourceId = Guid.NewGuid();

        await OpenAsync(sourceId, me.CompanyId!.Value, me.BranchId!.Value, sup.TeamId, await UserIdAsync("store1", ct), [], ct);

        var request = await RequestAsync(manager, sourceId, ct);
        request.CurrentLevel.ShouldBe(2);
        request.CanDecide.ShouldBeTrue();
        (await PendingAsync(supervisor, ct)).ShouldNotContain(c => c.SourceId == sourceId);
        var refused = await supervisor.PostAsJsonAsync($"/api/v1/gov/approvals/{request.Id}/decide", new { decision = "Approve", note = (string?)null }, ct);
        refused.IsSuccessStatusCode.ShouldBeFalse();

        var decided = await manager.PostAsJsonAsync($"/api/v1/gov/approvals/{request.Id}/decide", new { decision = "Approve", note = (string?)null }, ct);
        decided.StatusCode.ShouldBe(HttpStatusCode.OK, await decided.Content.ReadAsStringAsync(ct));
    }

    [Fact]
    public async Task ASupervisor_DelegatedTheVariancePermission_DecidesAtTheirLevel()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var gm = await factory.CreateClientForAsync("gm");
        var sup1 = await MeAsync(await factory.CreateClientForAsync("sup1"), ct);

        // مشرف جديد لفريق sup1، ثم تفويض فردي بسبب ومدة (ADR-0006)
        var userName = $"vsup-{Guid.NewGuid():N}"[..20];
        var created = await admin.PostAsJsonAsync("/api/v1/identity/users", new
        {
            userName, fullName = "مشرف مفوَّض بالفروق", temporaryPassword = SmartRepApiFactory.Password, roles = new[] { Roles.FieldSupervisor },
            scopeLevel = "Team", branchId = sup1.BranchId, teamId = sup1.TeamId,
        }, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(ct));
        var delegateId = await created.Content.ReadFromJsonAsync<Guid>(ct);
        var granted = await gm.PostAsJsonAsync($"/api/v1/identity/users/{delegateId}/permission-grants", new
        {
            permission = Permissions.Inventory.VarianceApprove, reason = "تفويض اعتماد فروق الفريق أثناء إجازة مدير المبيعات", expiresAtUtc = DateTime.UtcNow.AddDays(7),
        }, ct);
        granted.StatusCode.ShouldBe(HttpStatusCode.Created, await granted.Content.ReadAsStringAsync(ct));

        // القاعدة مشتركة بين الاختبارات: يُوقَف المفوَّض في النهاية فلا يغيّر مستوى بداية طلبات غيره
        try
        {
            var sourceId = Guid.NewGuid();
            await OpenAsync(sourceId, sup1.CompanyId!.Value, sup1.BranchId!.Value, sup1.TeamId, await UserIdAsync("store1", ct), [], ct);

            var delegated = await factory.CreateClientForAsync(userName);
            var request = await RequestAsync(delegated, sourceId, ct);
            request.CurrentLevel.ShouldBe(1);
            request.CanDecide.ShouldBeTrue();

            // المشرف نفسه بلا التفويض لا يقرر في الطلب ذاته
            var sup1Client = await factory.CreateClientForAsync("sup1");
            (await PendingAsync(sup1Client, ct)).ShouldNotContain(c => c.SourceId == sourceId);
            (await sup1Client.PostAsJsonAsync($"/api/v1/gov/approvals/{request.Id}/decide", new { decision = "Approve", note = (string?)null }, ct))
                .IsSuccessStatusCode.ShouldBeFalse();

            var decided = await delegated.PostAsJsonAsync($"/api/v1/gov/approvals/{request.Id}/decide", new { decision = "Approve", note = (string?)null }, ct);
            decided.StatusCode.ShouldBe(HttpStatusCode.OK, await decided.Content.ReadAsStringAsync(ct));
        }
        finally
        {
            (await admin.PutAsJsonAsync($"/api/v1/identity/users/{delegateId}/active", new { isActive = false }, CancellationToken.None)).EnsureSuccessStatusCode();
        }
    }

    private async Task OpenAsync(Guid sourceId, Guid companyId, Guid branchId, Guid? teamId, Guid requesterId, Guid[] parties, CancellationToken ct)
    {
        var requested = new ApprovalRequestedEvent(
            ApprovalTypes.TransferVariance, sourceId, "فرق استلام (اختبار)", "TRF-TEST", "نقص 3 وحدات", 3_000, 30_000, companyId, branchId, teamId,
            requesterId, "أمين المستودع", [requesterId, .. parties]);
        using var scope = factory.Services.CreateScope();
        foreach (var handler in scope.ServiceProvider.GetServices<IDomainEventHandler<ApprovalRequestedEvent>>())
        {
            await handler.Handle(requested, ct);
        }
    }

    private static async Task<Card> RequestAsync(HttpClient client, Guid sourceId, CancellationToken ct)
    {
        foreach (var box in new[] { "Pending", "Requested", "History" })
        {
            var response = await client.GetAsync($"/api/v1/gov/approvals?box={box}&type={ApprovalTypes.TransferVariance}&pageSize=200", ct);
            if (!response.IsSuccessStatusCode)
            {
                continue;
            }

            var found = (await response.Content.ReadFromJsonAsync<Page>(ct))!.Items.FirstOrDefault(c => c.SourceId == sourceId);
            if (found is not null)
            {
                return found;
            }
        }

        throw new InvalidOperationException("الطلب غير ظاهر لهذا المستخدم");
    }

    /// <summary>«بانتظار قراري».</summary>
    private static async Task<List<Card>> PendingAsync(HttpClient client, CancellationToken ct) =>
        (await client.GetFromJsonAsync<Page>($"/api/v1/gov/approvals?box=Mine&type={ApprovalTypes.TransferVariance}&pageSize=200", ct))!.Items;

    private static async Task<UserInfo> MeAsync(HttpClient client, CancellationToken ct) =>
        (await client.GetFromJsonAsync<UserInfo>("/api/v1/auth/me", ct))!;

    private static async Task<Guid> UserIdAsync(string userName, CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("SELECT Id FROM [identity].Users WHERE UserName = @u", connection);
        command.Parameters.AddWithValue("u", userName);
        return (Guid)(await command.ExecuteScalarAsync(ct))!;
    }
}
