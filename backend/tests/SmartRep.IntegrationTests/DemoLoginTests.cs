using System.Net;
using System.Net.Http.Json;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// الدخول السريع لحسابات العرض: متاح في بيئة التطوير فقط (Demo:QuickLogin)، يصدر جلسة كاملة بصلاحيات الحساب نفسه،
/// ولا يتجاوز قيود الحساب (الموقوف لا يدخل).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class DemoLoginTests(SmartRepApiFactory factory)
{
    private sealed record Account(string UserName, string FullName, string Role, string RoleName);

    private sealed record Profile(string UserName, List<string> Roles);

    private sealed record Auth(string AccessToken, Profile User);

    [Fact]
    public async Task QuickLogin_ListsAccounts_AndIssuesSessionForSelectedUser()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();

        var accounts = await client.GetFromJsonAsync<List<Account>>("/api/v1/auth/demo-accounts", ct);
        accounts!.ShouldContain(a => a.UserName == "sup1" && a.Role == "FieldSupervisor");
        accounts!.ShouldContain(a => a.UserName == "rep3" && a.RoleName == "مندوب المبيعات");

        var response = await client.PostAsJsonAsync("/api/v1/auth/demo-login", new { userName = "sup1", deviceId = "quick-login-test", deviceName = "test" }, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var auth = await response.Content.ReadFromJsonAsync<Auth>(ct);
        auth!.User.UserName.ShouldBe("sup1");
        auth.User.Roles.ShouldContain("FieldSupervisor");
        auth.AccessToken.ShouldNotBeNullOrEmpty();

        (await client.PostAsJsonAsync("/api/v1/auth/demo-login", new { userName = "no-such-user", deviceId = "x", deviceName = "x" }, ct)).IsSuccessStatusCode.ShouldBeFalse();

        // معرّف الجهاز إلزامي (تُربط الجلسة بالجهاز): خطأ تحقق لا خطأ خادم
        (await client.PostAsJsonAsync("/api/v1/auth/demo-login", new { userName = "sup1" }, ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
