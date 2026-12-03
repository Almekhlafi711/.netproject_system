using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Auth;
using SmartRep.IntegrationTests.Infrastructure;
using SmartRep.SharedKernel.Policies;

namespace SmartRep.IntegrationTests;

/// <summary>
/// F1.5: سجل أحداث الدخول (UC-01). كل محاولة تُسجَّل بنتيجتها من النتائج السبع، بالاسم كما أُدخل وبالعنوان والجهاز،
/// والرد على الاسم غير الموجود مطابق لكلمة المرور الخاطئة؛ وكلمة المرور لا تُكتب أبداً؛ والقراءة بصلاحية؛ والمهمة
/// الليلية تحذف ما تجاوز مدة الاحتفاظ فقط.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class SignInEventTests(SmartRepApiFactory factory)
{
    private const string FullName = "موظف اختبار سجل الدخول";

    private sealed record Item(Guid? UserId, string UserName, string? FullName, string Outcome, string? IpAddress, string DeviceId, string Platform);

    private sealed record Page(List<Item> Items, int TotalCount);

    private sealed record Device(Guid Id, string DeviceId);

    [Fact]
    public async Task UnknownUserName_IsRecordedWithNameAndIp_AndTheResponseMatchesAWrongPassword()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (_, userName) = await CreateEmployeeAsync(admin, ct);
        var ghost = $"ghost-{Guid.NewGuid():N}"[..20];

        var unknown = await LoginFromAsync("203.0.113.7", ghost, "Some-Passw0rd-1", ct);
        var wrong = await LoginFromAsync("203.0.113.8", userName, "Some-Passw0rd-1", ct);

        // لا فرق يكشف وجود الحساب: الحالة والرمز والعنوان والرسالة نفسها
        unknown.Status.ShouldBe(StatusCodes.Status401Unauthorized);
        unknown.ShouldBe(wrong);

        var recorded = (await EventsAsync(admin, $"search={ghost}", ct)).Items.ShouldHaveSingleItem();
        recorded.ShouldBe(new Item(null, ghost, null, "UnknownUser", "203.0.113.7", "phone-ip", "android"));
    }

    [Fact]
    public async Task EveryOutcome_OfAnAccount_IsRecorded_WithTheNameAsEntered()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var (userId, userName) = await CreateEmployeeAsync(admin, ct);
        var client = factory.CreateClient();
        const string wrongPassword = "Wrong-Secret-F15-x";

        (await Login(client, userName, SmartRepApiFactory.Password, "phone-1", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // الاسم بحروف كبيرة يطابق الحساب نفسه، ويُسجَّل كما أُدخل
        (await Login(client, userName.ToUpperInvariant(), wrongPassword, "phone-1", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        await SetActiveAsync(admin, userId, false, ct);
        (await Login(client, userName, SmartRepApiFactory.Password, "phone-1", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await SetActiveAsync(admin, userId, true, ct);

        var phone = (await admin.GetFromJsonAsync<List<Device>>($"/api/v1/identity/users/{userId}/devices", ct))!.Single(d => d.DeviceId == "phone-1");
        (await admin.PutAsJsonAsync($"/api/v1/identity/users/{userId}/devices/{phone.Id}", new { isApproved = true, isBlocked = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Login(client, userName, SmartRepApiFactory.Password, "phone-1", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        try
        {
            await SetPolicyAsync(admin, PolicyKeys.RequireApprovedDevice, "true", ct);
            (await Login(client, userName, SmartRepApiFactory.Password, "phone-2", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
        finally
        {
            await SetPolicyAsync(admin, PolicyKeys.RequireApprovedDevice, "false", ct);
        }

        // المحاولة الخامسة الفاشلة تقفل الحساب، وما بعدها مقفل ولو بكلمة المرور الصحيحة
        for (var attempt = 2; attempt <= 5; attempt++)
        {
            (await Login(client, userName, wrongPassword, "browser-1", ct, "web")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await Login(client, userName, SmartRepApiFactory.Password, "browser-1", ct, "web")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var events = (await EventsAsync(admin, $"userId={userId}&pageSize=50", ct)).Items;
        events.Select(e => e.Outcome).Reverse().ShouldBe(
        [
            "Succeeded", "InvalidPassword", "AccountDisabled", "DeviceBlocked", "DevicePendingApproval",
            "InvalidPassword", "InvalidPassword", "InvalidPassword", "LockedOut", "LockedOut",
        ]);
        events.ShouldAllBe(e => e.UserId == userId && e.FullName == FullName);
        events[^1].ShouldBe(new Item(userId, userName, FullName, "Succeeded", events[^1].IpAddress, "phone-1", "android"));
        events[^2].UserName.ShouldBe(userName.ToUpperInvariant());
        events[0].Platform.ShouldBe("web");

        // كل محاولة في سجل التدقيق آلياً، وكلمة المرور الخاطئة لا أثر لها في السجلين
        (await CountAsync("SELECT COUNT(*) FROM gov.AuditLogs WHERE EntityType = N'SignInEvent' AND NewValues LIKE N'%' + @p + N'%'", userName, ct))
            .ShouldBe(events.Count);
        (await CountAsync("SELECT COUNT(*) FROM gov.AuditLogs WHERE NewValues LIKE N'%' + @p + N'%'", wrongPassword, ct)).ShouldBe(0);
        (await CountAsync(
            "SELECT COUNT(*) FROM [identity].SignInEvents WHERE CONCAT(UserName, IpAddress, DeviceId, Platform) LIKE N'%' + @p + N'%'", wrongPassword, ct))
            .ShouldBe(0);
    }

    [Fact]
    public async Task Reading_NeedsUsersRead_AndFiltersAreValidated()
    {
        var ct = TestContext.Current.CancellationToken;

        (await (await factory.CreateClientForAsync("rep1")).GetAsync("/api/v1/identity/sign-in-events", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await (await factory.CreateClientForAsync("gm")).GetAsync("/api/v1/identity/sign-in-events", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        // الرفض مربوط بالحقل ليعرضه النموذج بجانبه
        await ShouldRejectField(admin, "outcome=Guessed", "Outcome", ct);
        await ShouldRejectField(admin, "fromUtc=2026-12-02&toUtc=2026-12-01", "ToUtc", ct);

        // الصفحة لا تتجاوز 100 في هذا السجل
        var page = await admin.GetFromJsonAsync<JsonElement>("/api/v1/identity/sign-in-events?pageSize=500", ct);
        page.GetProperty("pageSize").GetInt32().ShouldBe(100);
    }

    [Fact]
    public async Task NightlyPurge_DeletesOnlyEventsOlderThanTheRetentionPolicy()
    {
        var ct = TestContext.Current.CancellationToken;
        var marker = $"retention-{Guid.NewGuid():N}"[..24];
        await ExecuteAsync(
            """
            INSERT INTO [identity].SignInEvents (Id, UserName, Outcome, DeviceId, Platform, CreatedAtUtc)
            VALUES (NEWID(), @p, N'UnknownUser', N'older', N'web', DATEADD(month, -13, SYSUTCDATETIME())),
                   (NEWID(), @p, N'UnknownUser', N'newer', N'web', DATEADD(month, -11, SYSUTCDATETIME()));
            """, marker, ct);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var purge = scope.ServiceProvider.GetRequiredService<ICommandHandler<PurgeSignInEventsCommand, int>>();
            (await purge.Handle(new PurgeSignInEventsCommand(), ct)).Value.ShouldBeGreaterThanOrEqualTo(1);
        }

        (await CountAsync("SELECT COUNT(*) FROM [identity].SignInEvents WHERE UserName = @p AND DeviceId = N'older'", marker, ct)).ShouldBe(0);
        (await CountAsync("SELECT COUNT(*) FROM [identity].SignInEvents WHERE UserName = @p AND DeviceId = N'newer'", marker, ct)).ShouldBe(1);
    }

    // ---------------------------------------------------------------------------

    private sealed record Rejection(int Status, string? Code, string? Title, string? Detail);

    /// <summary>دخول من عنوان IP محدد، ويعيد ما في الرد مما قد يكشف وجود الحساب.</summary>
    private async Task<Rejection> LoginFromAsync(string ip, string userName, string password, CancellationToken ct)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(SmartRepApiFactory.RemoteIpHeader, ip);
        using var response = await Login(client, userName, password, "phone-ip", ct);

        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement;
        string? Text(string name) => body.TryGetProperty(name, out var value) ? value.GetString() : null;
        return new Rejection((int)response.StatusCode, Text("code"), Text("title"), Text("detail"));
    }

    private static async Task<(Guid Id, string UserName)> CreateEmployeeAsync(HttpClient admin, CancellationToken ct)
    {
        var userName = $"signin-{Guid.NewGuid():N}"[..21];
        var response = await admin.PostAsJsonAsync("/api/v1/identity/users", new
        {
            userName,
            fullName = FullName,
            temporaryPassword = SmartRepApiFactory.Password,
            roles = new[] { Roles.FinanceManager },
            scopeLevel = "Company",
        }, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(ct));
        return (await response.Content.ReadFromJsonAsync<Guid>(ct), userName);
    }

    private static Task<HttpResponseMessage> Login(
        HttpClient client, string userName, string password, string deviceId, CancellationToken ct, string platform = "android") =>
        client.PostAsJsonAsync("/api/v1/auth/login", new { userName, password, deviceId, deviceName = "Integration Test", platform }, ct);

    private static async Task<Page> EventsAsync(HttpClient admin, string query, CancellationToken ct) =>
        (await admin.GetFromJsonAsync<Page>($"/api/v1/identity/sign-in-events?{query}", ct))!;

    private static async Task ShouldRejectField(HttpClient admin, string query, string field, CancellationToken ct)
    {
        using var response = await admin.GetAsync($"/api/v1/identity/sign-in-events?{query}", ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, body);
        JsonDocument.Parse(body).RootElement.GetProperty("errors").TryGetProperty(field, out _).ShouldBeTrue(body);
    }

    private static async Task SetActiveAsync(HttpClient admin, Guid userId, bool isActive, CancellationToken ct) =>
        (await admin.PutAsJsonAsync($"/api/v1/identity/users/{userId}/active", new { isActive }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

    private static async Task SetPolicyAsync(HttpClient admin, string key, string value, CancellationToken ct) =>
        (await admin.PutAsJsonAsync($"/api/v1/gov/policies/{key}", new { value }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

    private static async Task<int> CountAsync(string sql, string parameter, CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@p", parameter);
        return (int)(await command.ExecuteScalarAsync(ct))!;
    }

    private static async Task ExecuteAsync(string sql, string parameter, CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@p", parameter);
        await command.ExecuteNonQueryAsync(ct);
    }
}
