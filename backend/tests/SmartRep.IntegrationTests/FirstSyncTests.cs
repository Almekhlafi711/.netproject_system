using System.Net;
using Microsoft.Data.SqlClient;
using SmartRep.Integration.Infrastructure.Jobs;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// F1.9b: المزامنة الأولى عند بدء الخادم، على تثبيت جديد بقاعدته الخاصة يُبدأ ثلاث مرات كما في الواقع: والـ ERP متعطل،
/// ثم وهو متاح، ثم بعد أن تمت المزامنة. لا أحد يستدعي المزامنة في أي منها: الخادم وحده.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class FirstSyncTests(SmartRepApiFactory factory)
{
    private static readonly string Database = SmartRepApiFactory.ConnectionStringFor("SmartRep_Tests_FreshInstall");

    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(2);

    [Fact]
    public async Task FreshInstall_SyncsOnStart_WithoutWaitingOrAnyone_AndNotAgainOnceSynced()
    {
        var ct = TestContext.Current.CancellationToken;
        await SmartRepApiFactory.DropDatabaseAsync(Database);
        try
        {
            // 1) أول بدء والـ ERP متعطل: الخادم يعمل ويُدخل، والمزامنة الأولى تسجل فشل المسارين ولا فروع
            await using (var down = new FreshInstallFactory(Database, accounting: null))
            {
                var client = down.CreateClient();
                (await client.GetAsync("/health", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
                await SmartRepApiFactory.LoginAsync(client, SmartRepApiFactory.AdminUser, SmartRepApiFactory.Password, "android");

                await EventuallyAsync("فشل المسارين في المزامنة الأولى", () => RunsAsync("Failed", ct), 2, ct);
                (await CountAsync("SELECT COUNT(*) FROM org.Branches", ct)).ShouldBe(0);
            }

            // 2) البدء التالي والـ ERP متاح: الشركة والفروع تصل دون انتظار موعد ودون تدخل
            await using (var up = new FreshInstallFactory(Database, factory.Simulator))
            {
                _ = up.Server;
                await EventuallyAsync("فروع المحاكي", () => CountAsync("SELECT COUNT(*) FROM org.Branches WHERE Code IN (N'HQ', N'ADN', N'TAZ')", ct), 3, ct);
                await EventuallyAsync("نجاح المسارين في المزامنة الأولى", () => RunsAsync("Succeeded", ct), 2, ct);
                (await CountAsync("SELECT COUNT(*) FROM org.Companies WHERE Name = N'شركة التوزيع'", ct)).ShouldBe(0); // الاسم من الـ ERP لا من الزرع
            }

            // 3) بدء على قاعدة سبقت مزامنتها: مهمة المزامنة الأولى تعمل ولا تشغّل شيئاً
            var runsBefore = await CountAsync("SELECT COUNT(*) FROM erp.SyncRuns", ct);
            await using (var again = new FreshInstallFactory(Database, factory.Simulator))
            {
                _ = again.Server;
                await EventuallyAsync(
                    "انتهاء مهمة المزامنة الأولى في البدء الثالث",
                    () => CountAsync($"SELECT COUNT(*) FROM hangfire.Job WHERE StateName = N'Succeeded' AND InvocationData LIKE N'%{nameof(IntegrationJobs.RunFirstSyncAsync)}%'", ct),
                    3,
                    ct);
            }

            (await CountAsync("SELECT COUNT(*) FROM erp.SyncRuns", ct)).ShouldBe(runsBefore);
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await SmartRepApiFactory.DropDatabaseAsync(Database);
        }
    }

    private static Task<int> RunsAsync(string status, CancellationToken ct) => CountAsync(
        $"SELECT COUNT(*) FROM erp.SyncRuns WHERE TriggeredBy = N'{IntegrationJobs.FirstSyncTrigger}' AND Status = N'{status}'", ct);

    private static async Task<int> CountAsync(string sql, CancellationToken ct)
    {
        await using var connection = new SqlConnection(Database);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        return (int)(await command.ExecuteScalarAsync(ct))!;
    }

    /// <summary>ينتظر حتى يبلغ العدد المتوقع (المهمة في الخلفية)، ويفشل بالعدد الأخير إن لم يبلغه.</summary>
    private static async Task EventuallyAsync(string what, Func<Task<int>> count, int expected, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + Patience;
        var last = await count();
        while (last != expected && DateTime.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
            last = await count();
        }

        last.ShouldBe(expected, what);
    }
}
