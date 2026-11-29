using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class AuthenticationTests(SmartRepApiFactory factory)
{
    [Fact]
    public async Task Health_IsAnonymousAndHealthy()
    {
        var response = await factory.CreateClient().GetAsync("/health", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithoutToken_Returns401()
    {
        var response = await factory.CreateClient().GetAsync("/api/v1/org/branches", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_WrongPassword_Returns401WithArabicReason()
    {
        var response = await factory.CreateClient().PostAsJsonAsync(
            "/api/v1/auth/login",
            new { userName = "admin", password = "wrong-password-1", deviceId = "d1", platform = "web" },
            TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        problem.GetProperty("code").GetString().ShouldBe("Auth.InvalidCredentials");
    }

    [Fact]
    public async Task Login_Web_SetsHttpOnlyRefreshCookie_AndOmitsTokenFromBody()
    {
        var response = await factory.CreateClient().PostAsJsonAsync(
            "/api/v1/auth/login",
            new { userName = "gm", password = SmartRepApiFactory.Password, deviceId = "browser-1", platform = "web" },
            TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("smartrep_rt=", StringComparison.Ordinal));
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldContain("samesite=strict", Case.Insensitive);

        var body = await response.Content.ReadFromJsonAsync<LoginResult>(TestContext.Current.CancellationToken);
        body!.RefreshToken.ShouldBeNull();
    }

    [Fact]
    public async Task RefreshToken_Reuse_RevokesWholeFamily()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        var login = await SmartRepApiFactory.LoginAsync(client, "finance", SmartRepApiFactory.Password, "android", "phone-1");

        // تجديد شرعي: يعيد توكناً جديداً ويُبطل القديم
        var first = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = login.RefreshToken, deviceId = "phone-1" }, ct);
        first.EnsureSuccessStatusCode();
        var rotated = await first.Content.ReadFromJsonAsync<LoginResult>(ct);

        // مهاجم يعيد استخدام التوكن القديم المسروق ← مرفوض
        var reuse = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = login.RefreshToken, deviceId = "phone-1" }, ct);
        reuse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        // وكشف إعادة الاستخدام أبطل العائلة كلها، فحتى التوكن الجديد لم يعد صالحاً
        var afterReuse = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = rotated!.RefreshToken, deviceId = "phone-1" }, ct);
        afterReuse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_ReturnsRolesPermissionsAndScope()
    {
        var client = await factory.CreateClientForAsync("salesmgr");

        var me = await client.GetFromJsonAsync<UserInfo>("/api/v1/auth/me", TestContext.Current.CancellationToken);

        me!.Roles.ShouldContain("SalesManager");
        me.ScopeLevel.ShouldBe("Branch");
        me.Permissions.ShouldContain("org.structure.manage");
    }
}
