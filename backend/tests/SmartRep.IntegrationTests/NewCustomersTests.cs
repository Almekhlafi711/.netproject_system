using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Integration.Application.Sync;
using SmartRep.Integration.Domain.Sync;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// F3.14 (قرار بوابة سبرنت 3، القرار 4): «جديد هذا الشهر» من بدأ التعامل مع الشركة هذا الشهر، لا من وصل سجله إلى نظامنا. على
/// تثبيت جديد بقاعدته ومحاكيه: الشركة عندها في الـ ERP آلاف العملاء قبل أن تُركَّب المنصة، فيصلون في التحميل الأول.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class NewCustomersTests
{
    private static readonly string Database = SmartRepApiFactory.ConnectionStringFor("SmartRep_Tests_NewCustomers");

    /// <summary>عملاء الشركة في الـ ERP قبل التركيب، فوق العشرين الذين في المحاكي.</summary>
    private const int Loaded = 5_000;

    private const string Feed = SyncFeedCatalog.Names.Customers;

    private sealed record Stats(int Total, int NewThisMonth);

    [Fact]
    public async Task BulkLoadIsNotNew_APlatformAndAnErpCustomerAre_AndAResyncChangesNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        await SmartRepApiFactory.DropDatabaseAsync(Database);
        await using var simulator = new CompanySimulatorFactory();
        using (var erp = ErpClient(simulator))
        {
            for (var i = 1; i <= Loaded; i++)
            {
                (await erp.PutAsJsonAsync($"/simulator/crm/customers/C-{20_000 + i:D5}", Customer($"عميل قائم {i}"), ct)).EnsureSuccessStatusCode();
            }
        }

        try
        {
            await using var app = new FreshInstallFactory(Database, simulator);
            _ = app.Server;

            // 1) التحميل الأول عند بدء الخادم: 5,020 عميلاً، ولا أحد منهم «جديد هذا الشهر»
            await EventuallyAsync(() => CountAsync($"SELECT COUNT(*) FROM erp.SyncStates WHERE Feed = N'{Feed}' AND LastSuccessAtUtc IS NOT NULL", ct), ct);
            var admin = await SignInAsync(app, SmartRepApiFactory.AdminUser, ct);
            var hq = await ScalarAsync<Guid>("SELECT Id FROM org.Branches WHERE Code = N'HQ'", ct);
            var gm = await UserAsync(app, admin, "gm.new", Roles.GeneralManager, "Company", null, ct);
            (await StatsAsync(gm, ct)).ShouldBe(new Stats(Loaded + 20, 0));

            // 2) عميل من المنصة: مستهدف يرفعه مندوب ويعتمده مدير المبيعات اليوم ← 1
            var rep = await UserAsync(app, admin, "rep.new", Roles.SalesRep, "Branch", hq, ct);
            var manager = await UserAsync(app, admin, "mgr.new", Roles.SalesManager, "Branch", hq, ct);
            var submitted = await rep.PostAsJsonAsync("/api/v1/crm/prospects",
                new { branchId = hq, name = "بقالة افتُتحت هذا الشهر", segment = "Retail", latitude = 15.40m, longitude = 44.19m }, ct);
            submitted.StatusCode.ShouldBe(HttpStatusCode.Created, await submitted.Content.ReadAsStringAsync(ct));
            var prospectId = await submitted.Content.ReadFromJsonAsync<Guid>(ct);
            var approved = await manager.PostAsJsonAsync($"/api/v1/crm/prospects/{prospectId}/approve",
                new { creditLimit = 100_000, paymentTermDays = 7, assignToSubmitter = false }, ct);
            approved.StatusCode.ShouldBe(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync(ct));
            (await StatsAsync(gm, ct)).NewThisMonth.ShouldBe(1);

            // 3) عميل فتحه محاسب الشركة في الـ ERP بعد التركيب، يصل بالمزامنة التالية ← 2
            using (var erp = ErpClient(simulator))
            {
                (await erp.PutAsJsonAsync("/simulator/crm/customers/C-29001", Customer("عميل فُتح في الـ ERP هذا الشهر"), ct)).EnsureSuccessStatusCode();
            }

            (await SyncAsync(app, ct)).Created.ShouldBe(1);
            (await StatsAsync(gm, ct)).ShouldBe(new Stats(Loaded + 22, 2));

            // 4) إعادة مزامنة الكل من البداية (تصفير نقطة المزامنة): يصل الـ 5,000 مرة أخرى، ولا يصير أحد منهم جديداً ← يبقى 2
            var it = await UserAsync(app, admin, "it.new", Roles.ItAdmin, "None", null, ct);
            (await it.PostAsync($"/api/v1/integration/sync/{Feed}/reset", null, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
            var resync = await SyncAsync(app, ct);
            (resync.Fetched, resync.Created).ShouldBe((Loaded + 21, 0));
            (await StatsAsync(gm, ct)).ShouldBe(new Stats(Loaded + 22, 2));
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await SmartRepApiFactory.DropDatabaseAsync(Database);
        }
    }

    private static object Customer(string name) => new { name, creditLimit = 200_000, paymentTermDays = 15, priceListCode = "RTL", branchCode = "HQ" };

    private static HttpClient ErpClient(CompanySimulatorFactory simulator)
    {
        var client = simulator.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", CompanySimulatorFactory.ApiKey);
        return client;
    }

    private static async Task<Stats> StatsAsync(HttpClient client, CancellationToken ct) =>
        (await client.GetFromJsonAsync<Stats>("/api/v1/crm/customers/stats", ct))!;

    private static async Task<SyncRun> SyncAsync(FreshInstallFactory app, CancellationToken ct)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var companyId = (await scope.ServiceProvider.GetRequiredService<IOrganizationDirectory>().GetCompanyIdsAsync(ct))[0];
        var orchestrator = scope.ServiceProvider.GetRequiredService<SyncOrchestrator>();
        var run = (await orchestrator.RunAsync(companyId, orchestrator.Find(Feed)!, "اختبار", ct)).ShouldNotBeNull();
        run.Error.ShouldBeNull();
        return run;
    }

    private static async Task<HttpClient> SignInAsync(FreshInstallFactory app, string userName, CancellationToken ct)
    {
        var client = app.CreateClient();
        var login = await SmartRepApiFactory.LoginAsync(client, userName, SmartRepApiFactory.Password, "web");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        ct.ThrowIfCancellationRequested();
        return client;
    }

    /// <summary>ينشئه المسؤول بكلمة مرور مؤقتة ويُدخله من المتصفح (لا اعتماد جهاز).</summary>
    private static async Task<HttpClient> UserAsync(
        FreshInstallFactory app, HttpClient admin, string userName, string role, string scopeLevel, Guid? branchId, CancellationToken ct)
    {
        var created = await admin.PostAsJsonAsync("/api/v1/identity/users", new
        {
            userName,
            fullName = $"مستخدم {userName}",
            temporaryPassword = SmartRepApiFactory.Password,
            roles = new[] { role },
            scopeLevel,
            branchId,
        }, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(ct));
        return await SignInAsync(app, userName, ct);
    }

    private static Task<int> CountAsync(string sql, CancellationToken ct) => ScalarAsync<int>(sql, ct);

    private static async Task<T> ScalarAsync<T>(string sql, CancellationToken ct)
    {
        await using var connection = new SqlConnection(Database);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(ct))!;
    }

    /// <summary>ينتظر المزامنة الأولى في الخلفية حتى ينجح مسار العملاء.</summary>
    private static async Task EventuallyAsync(Func<Task<int>> count, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(3);
        while (await count() == 0)
        {
            DateTime.UtcNow.ShouldBeLessThan(deadline, "لم تكتمل المزامنة الأولى للعملاء");
            await Task.Delay(500, ct);
        }
    }
}
