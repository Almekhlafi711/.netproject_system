using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Http.Resilience;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Integration.Application.Sync;
using SmartRep.Integration.Infrastructure.Jobs;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// F1.9b: المزامنة الأولى عند بدء الخادم، على تثبيت جديد بقاعدته الخاصة يُبدأ ثلاث مرات كما في الواقع: والـ ERP متعطل،
/// ثم وهو متاح، ثم بعد أن تمت المزامنة. لا أحد يستدعي المزامنة في أي منها: الخادم وحده.
/// ومعه القرار 3 من مراجعة الصلاحيات (F1.11): admin لا يشغّل المزامنة، ويصل إليها على التثبيت الفارغ بمسؤول تقنية ينشئه.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class FirstSyncTests(SmartRepApiFactory factory)
{
    private static readonly string Database = SmartRepApiFactory.ConnectionStringFor("SmartRep_Tests_FreshInstall");

    private const string ItAdminName = "مسؤول التقنية الأول";

    /// <summary>كل المسارات المجدولة (الشركة والفروع، والفئات والأصناف، وقوائم الأسعار، والعملاء): أنظمتها كلها مضبوطة على المحاكي.</summary>
    private static readonly int Feeds = SyncFeedCatalog.All.Count;

    /// <summary>
    /// أقصى انتظار، لا مدة: والـ ERP متعطل لا يُسجَّل فشل المسار إلا بعد أن تستنفد المرونة القياسية إعاداتها، والمسارات تعمل واحداً
    /// بعد الآخر؛ فالسقف مهلة الطلب الكلية لكل مسار، ودقيقة لالتقاط المهمة. كان دقيقتين ثابتتين فضاق حين صارت المسارات ستة، وفي
    /// الحزمة الكاملة (خوادم متوازية وتأخير عشوائي) سُجّل فشل خمسة منها فقط في الدقيقتين.
    /// </summary>
    private static readonly TimeSpan Patience = new HttpStandardResilienceOptions().TotalRequestTimeout.Timeout * Feeds + TimeSpan.FromMinutes(1);

    [Fact]
    public async Task FreshInstall_SyncsOnStart_WithoutWaitingOrAnyone_AndNotAgainOnceSynced()
    {
        var ct = TestContext.Current.CancellationToken;
        await SmartRepApiFactory.DropDatabaseAsync(Database);
        try
        {
            // 1) أول بدء والـ ERP متعطل: الخادم يعمل ويُدخل، والمزامنة الأولى تسجل فشل كل المسارات ولا فروع
            await using (var down = new FreshInstallFactory(Database, simulator: null))
            {
                var admin = down.CreateClient();
                (await admin.GetAsync("/health", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
                await AuthorizeAsync(admin, SmartRepApiFactory.AdminUser);

                await EventuallyAsync("فشل المسارات في المزامنة الأولى", () => RunsAsync("Failed", ct), Feeds, ct);
                (await CountAsync("SELECT COUNT(*) FROM org.Branches", ct)).ShouldBe(0);

                // F1.11 (القرار 3): المزامنة اليدوية لمسؤول التقنية لا لـ admin، وadmin يصل إليها على تثبيت فارغ
                // بإنشاء مسؤول تقنية: نطاقه «بلا» فلا يحتاج فرعاً، ودخول المتصفح لا يحتاج اعتماد جهاز
                (await admin.PostAsJsonAsync("/api/v1/integration/sync/run", new { feed = (string?)null }, ct)).StatusCode
                    .ShouldBe(HttpStatusCode.Forbidden);
                var created = await admin.PostAsJsonAsync("/api/v1/identity/users", new
                {
                    userName = "itfirst",
                    fullName = ItAdminName,
                    temporaryPassword = SmartRepApiFactory.Password,
                    roles = new[] { Roles.ItAdmin },
                    scopeLevel = "None",
                }, ct);
                created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(ct));

                var it = down.CreateClient();
                await AuthorizeAsync(it, "itfirst", "web");
                (await it.PostAsJsonAsync("/api/v1/integration/sync/run", new { feed = (string?)null }, ct)).StatusCode
                    .ShouldBe(HttpStatusCode.Accepted);
                await EventuallyAsync("تشغيل مسؤول التقنية للمسارات", () => CountAsync(
                    $"SELECT COUNT(*) FROM erp.SyncRuns WHERE TriggeredBy = N'{ItAdminName}' AND Status = N'Failed'", ct), Feeds, ct);
            }

            // 2) البدء التالي والـ ERP متاح: الشركة والفروع والأصناف تصل دون انتظار موعد ودون تدخل
            await using (var up = new FreshInstallFactory(Database, factory.Simulator))
            {
                _ = up.Server;
                await EventuallyAsync("فروع المحاكي", () => CountAsync("SELECT COUNT(*) FROM org.Branches WHERE Code IN (N'HQ', N'ADN', N'TAZ')", ct), 3, ct);
                await EventuallyAsync("نجاح المسارات في المزامنة الأولى", () => RunsAsync("Succeeded", ct), Feeds, ct);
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

    private static async Task AuthorizeAsync(HttpClient client, string userName, string platform = "android")
    {
        var login = await SmartRepApiFactory.LoginAsync(client, userName, SmartRepApiFactory.Password, platform);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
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
