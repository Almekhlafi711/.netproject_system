extern alias simulator;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Identity.Application.Auth;
using SmartRep.Integration.Application.Sync;
using SmartRep.IntegrationTests.Infrastructure;
using BranchChange = simulator::SmartRep.CompanySimulator.Systems.Accounting.BranchChange;

namespace SmartRep.IntegrationTests.Security;

/// <summary>التشديد الأمني لوحدة الهوية (الوحدة 2، D4)، كل بند بنقطته الفعلية.</summary>
[Collection(ApiCollection.Name)]
public sealed class IdentityHardeningTests(SmartRepApiFactory factory)
{
    private sealed record Page<T>(List<T> Items, int TotalCount);

    private sealed record UserRow(Guid Id, string UserName, Guid? BranchId, Guid? TeamId);

    private sealed record TeamRow(Guid Id, Guid BranchId, string Code);

    private sealed record BranchRow(Guid Id, string Code);

    [Fact]
    public async Task TemporaryPassword_IsEnforcedByTheServer()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var userName = $"tmp-{Guid.NewGuid():N}"[..16];
        (await admin.PostAsJsonAsync("/api/v1/identity/users", new
        {
            userName, fullName = "موظف جديد", temporaryPassword = SmartRepApiFactory.Password, roles = new[] { "FinanceManager" }, scopeLevel = "Company",
        }, ct)).StatusCode.ShouldBe(HttpStatusCode.Created);

        var client = factory.CreateClient();
        var session = await SmartRepApiFactory.LoginAsync(client, userName, SmartRepApiFactory.Password, "android", "tmp");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

        // قبل التغيير: لا شيء إلا بياناته وتغييرها
        await ShouldFail(client.GetAsync("/api/v1/org/branches", ct), HttpStatusCode.Forbidden, "Auth.PasswordChangeRequired", ct);
        (await client.GetAsync("/api/v1/auth/me", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.PostAsJsonAsync("/api/v1/auth/change-password", new { currentPassword = SmartRepApiFactory.Password, newPassword = "Changed-Passw0rd-2026" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // التوكن ذو العلامة أُبطل بتغيير البصمة، والجلسة الجديدة تصل إلى كل ما يحق له
        (await client.GetAsync("/api/v1/org/branches", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var renewed = await SmartRepApiFactory.LoginAsync(client, userName, "Changed-Passw0rd-2026", "android", "tmp");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", renewed.AccessToken);
        (await client.GetAsync("/api/v1/org/branches", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task NobodyChangesTheirOwnAccess_OrResetsTheirOwnPassword()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var me = await admin.GetFromJsonAsync<UserRow>("/api/v1/auth/me", ct);

        await ShouldFail(
            admin.PutAsJsonAsync($"/api/v1/identity/users/{me!.Id}/access", new { roles = new[] { "SystemAdmin" }, scopeLevel = "None" }, ct),
            HttpStatusCode.UnprocessableEntity, "Identity.CannotChangeOwnAccess", ct);
        await ShouldFail(
            admin.PostAsJsonAsync($"/api/v1/identity/users/{me.Id}/reset-password", new { temporaryPassword = "Another-Passw0rd-1" }, ct),
            HttpStatusCode.UnprocessableEntity, "Identity.CannotResetOwnPassword", ct);
    }

    [Fact]
    public async Task ScopeUnits_MustExistBeActiveAndConsistent()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var gm = await factory.CreateClientForAsync("gm");
        var teams = (await gm.GetFromJsonAsync<Page<TeamRow>>("/api/v1/org/teams?pageSize=100", ct))!.Items;
        var hqTeam = teams.Single(t => t.Code == "TM-A");
        var adenTeam = teams.Single(t => t.Code == "TM-ADN");

        object User(Guid? branchId, Guid? teamId) => new
        {
            userName = $"sc-{Guid.NewGuid():N}"[..16], fullName = "مشرف", temporaryPassword = SmartRepApiFactory.Password,
            roles = new[] { "FieldSupervisor" }, scopeLevel = "Team", branchId, teamId,
        };

        await ShouldFail(admin.PostAsJsonAsync("/api/v1/identity/users", User(Guid.NewGuid(), hqTeam.Id), ct), HttpStatusCode.UnprocessableEntity, "Identity.ScopeBranchInvalid", ct);
        await ShouldFail(admin.PostAsJsonAsync("/api/v1/identity/users", User(hqTeam.BranchId, adenTeam.Id), ct), HttpStatusCode.UnprocessableEntity, "Identity.ScopeTeamInvalid", ct);
        await ShouldFail(admin.PostAsJsonAsync("/api/v1/identity/users", User(hqTeam.BranchId, Guid.NewGuid()), ct), HttpStatusCode.UnprocessableEntity, "Identity.ScopeTeamInvalid", ct);

        // فرع أوقفه الـ ERP: لا حساب جديد فيه، ولا نقل إليه
        factory.Simulator.Accounting.Change("ADN", new BranchChange(null, null, false)).ShouldNotBeNull();
        try
        {
            await ErpSync.RunAsync(factory, SyncFeedCatalog.Names.Branches, ct);
            await ShouldFail(admin.PostAsJsonAsync("/api/v1/identity/users", User(adenTeam.BranchId, adenTeam.Id), ct), HttpStatusCode.UnprocessableEntity, "Identity.ScopeBranchInvalid", ct);
            await ShouldFail(
                gm.PutAsJsonAsync($"/api/v1/staffing/teams/{adenTeam.Id}/supervisor", new { supervisorId = (Guid?)null, reason = "اختبار" }, ct),
                HttpStatusCode.UnprocessableEntity, "Staffing.BranchInactive", ct);
        }
        finally
        {
            factory.Simulator.Accounting.Change("ADN", new BranchChange(null, null, true));
            await ErpSync.RunAsync(factory, SyncFeedCatalog.Names.Branches, ct);
        }
    }

    [Fact]
    public async Task OldRefreshTokens_AreCleanedUp()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var me = await admin.GetFromJsonAsync<UserRow>("/api/v1/auth/me", ct);

        var stale = Guid.NewGuid();
        var fresh = Guid.NewGuid();
        await using (var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString))
        {
            await connection.OpenAsync(ct);
            await using var command = new SqlCommand(
                $"""
                INSERT INTO [identity].RefreshTokens (Id, UserId, TokenHash, FamilyId, DeviceId, CreatedAtUtc, ExpiresAtUtc, RevokedAtUtc, RevokedReason)
                VALUES ('{stale}', '{me!.Id}', '{stale:N}', NEWID(), N'old', DATEADD(day, -60, SYSUTCDATETIME()), DATEADD(day, -53, SYSUTCDATETIME()), DATEADD(day, -59, SYSUTCDATETIME()), N'logout'),
                       ('{fresh}', '{me.Id}', '{fresh:N}', NEWID(), N'new', SYSUTCDATETIME(), DATEADD(day, -1, SYSUTCDATETIME()), NULL, NULL)
                """, connection);
            await command.ExecuteNonQueryAsync(ct);
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var job = scope.ServiceProvider.GetRequiredService<ICommandHandler<CleanupRefreshTokensCommand, int>>();
            (await job.Handle(new CleanupRefreshTokensCommand(), ct)).Value.ShouldBeGreaterThanOrEqualTo(1);
        }

        await using (var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString))
        {
            await connection.OpenAsync(ct);
            await using var command = new SqlCommand($"SELECT COUNT(*) FROM [identity].RefreshTokens WHERE Id IN ('{stale}', '{fresh}')", connection);
            ((int)(await command.ExecuteScalarAsync(ct))!).ShouldBe(1, "القديم يُحذف، والمنتهي حديثاً يبقى حتى يمضي عليه 30 يوماً");
        }
    }

    private static async Task ShouldFail(Task<HttpResponseMessage> request, HttpStatusCode status, string code, CancellationToken ct)
    {
        using var response = await request;
        var body = await response.Content.ReadAsStringAsync(ct);
        response.StatusCode.ShouldBe(status, body);
        JsonDocument.Parse(body).RootElement.GetProperty("code").GetString().ShouldBe(code);
    }
}
