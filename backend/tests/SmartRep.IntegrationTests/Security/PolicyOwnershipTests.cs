using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using SmartRep.IntegrationTests.Infrastructure;
using SmartRep.SharedKernel.Policies;

namespace SmartRep.IntegrationTests.Security;

/// <summary>
/// F2.7 (القرار D2.2، BR-03، UC-30): لكل فئة سياسات صاحبها. التجارية (الاعتماد، الميدان، التخطيط، المبيعات) للمدير العام،
/// والتقنية (الأمن، التتبع، التنبؤ) لمسؤول التقنية ومسؤول النظام؛ فلا يضبط مسؤول ضابطاً تجارياً، ولا يضبط المدير العام إعداداً
/// تقنياً، ويرى كلٌّ فئاته وحدها. كل تعديل ناجح هنا يُعاد لقيمته في نهايته.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PolicyOwnershipTests(SmartRepApiFactory factory)
{
    private static readonly string[] Business = ["approval", "field", "inventory", "planning", "sales"];
    private static readonly string[] Technical = ["forecast", "security", "tracking"];

    private sealed record Policy(string Key, string Value, string Category);

    [Fact]
    public async Task SystemAdmin_CannotChangeAnApprovalLimit()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateClientForAsync(SmartRepApiFactory.AdminUser);
        var gm = await factory.CreateClientForAsync("gm");

        await RefusedAsync(admin, PolicyKeys.ApprovalLevel1MaxAmount, "900000000", ct);
    }

    [Fact]
    public async Task GeneralManager_SetsBusinessPolicies_ButNotTechnicalOnes()
    {
        var ct = TestContext.Current.CancellationToken;
        var gm = await factory.CreateClientForAsync("gm");

        await ChangesAndRestoresAsync(gm, PolicyKeys.ApprovalLevel1MaxAmount, "450000", ct);
        await ChangesAndRestoresAsync(gm, PolicyKeys.ClosingCashTolerance, "1500", ct);

        await RefusedAsync(gm, PolicyKeys.GpsIntervalSeconds, "120", ct);
        await RefusedAsync(gm, PolicyKeys.SessionIdleMinutes, "60", ct);
    }

    [Theory]
    [InlineData("itadmin")]
    [InlineData(SmartRepApiFactory.AdminUser)]
    public async Task Administrators_SetTechnicalPolicies_ButNoBusinessOne(string userName)
    {
        var ct = TestContext.Current.CancellationToken;
        var client = await factory.CreateClientForAsync(userName);

        await ChangesAndRestoresAsync(client, PolicyKeys.ForecastHorizonDays, "45", ct);

        await RefusedAsync(client, PolicyKeys.ApprovalLevel2MaxAmount, "3000000", ct);
        await RefusedAsync(client, PolicyKeys.RepMaxDiscountPercent, "40", ct);
        await RefusedAsync(client, PolicyKeys.ClosingCashTolerance, "9000000", ct);
        await RefusedAsync(client, PolicyKeys.MaxDailyVisits, "70", ct);
    }

    [Theory]
    [InlineData("gm", true)]
    [InlineData("itadmin", false)]
    [InlineData(SmartRepApiFactory.AdminUser, false)]
    public async Task EachOwner_SeesOnlyTheirCategories(string userName, bool business)
    {
        var ct = TestContext.Current.CancellationToken;
        var client = await factory.CreateClientForAsync(userName);

        var all = await ListAsync(client, null, ct);
        var otherSide = business ? Technical[0] : Business[0];
        var foreign = await ListAsync(client, otherSide, ct);

        all.Select(p => p.Category).Distinct().Order().ShouldBe(business ? Business : Technical);
        foreign.ShouldBeEmpty();
    }

    [Fact]
    public async Task NoPolicyPermission_NoList()
    {
        var ct = TestContext.Current.CancellationToken;
        var salesManager = await factory.CreateClientForAsync("salesmgr");


        (await salesManager.GetAsync("/api/v1/gov/policies", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await RefusedAsync(salesManager, PolicyKeys.RepMaxDiscountPercent, "40", ct);
    }

    private static async Task ChangesAndRestoresAsync(HttpClient client, string key, string value, CancellationToken ct)
    {
        var before = await ValueAsync(client, key, ct);
        before.ShouldNotBe(value);
        try
        {
            (await PutAsync(client, key, value, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent, key);
            (await ValueAsync(client, key, ct)).ShouldBe(value);
        }
        finally
        {
            await PutAsync(client, key, before, ct);
        }
    }

    /// <summary>
    /// محاولة تعديل مرفوضة بـ 403 لا تغيّر القيمة المحفوظة (تُقرأ من القاعدة، لا بعين أحد)؛ وإن قُبلت خطأً تُعاد قيمتها
    /// فلا تمس الاختبارات التالية.
    /// </summary>
    private static async Task RefusedAsync(HttpClient client, string key, string value, CancellationToken ct)
    {
        var before = await StoredAsync(key, ct);
        before.ShouldNotBe(value);
        var response = await PutAsync(client, key, value, ct);
        try
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, key);
            (await StoredAsync(key, ct)).ShouldBe(before, key);
        }
        finally
        {
            if (response.IsSuccessStatusCode)
            {
                await PutAsync(client, key, before, ct);
            }
        }
    }

    private static async Task<string> StoredAsync(string key, CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("SELECT [Value] FROM gov.SystemPolicies WHERE [Key] = @key", connection);
        command.Parameters.AddWithValue("@key", key);
        return (string)(await command.ExecuteScalarAsync(ct))!;
    }

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, string key, string value, CancellationToken ct) =>
        client.PutAsJsonAsync($"/api/v1/gov/policies/{key}", new { value }, ct);

    private static async Task<List<Policy>> ListAsync(HttpClient client, string? category, CancellationToken ct)
    {
        var response = await client.GetAsync($"/api/v1/gov/policies{(category is null ? string.Empty : $"?category={category}")}", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<List<Policy>>(ct))!;
    }

    private static async Task<string> ValueAsync(HttpClient client, string key, CancellationToken ct) =>
        (await ListAsync(client, null, ct)).Single(p => p.Key == key).Value;
}
