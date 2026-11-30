using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.DemoData;
using SmartRep.Integration.Infrastructure.CompanySystems;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.IntegrationTests.Infrastructure;

/// <summary>
/// يشغّل الـ API في الذاكرة على قاعدة اختبار مستقلة تُحذف وتُنشأ من جديد في بداية كل تشغيل للاختبارات،
/// فتبدأ الاختبارات دائماً من حالة معروفة (الشركة، الفرع الرئيسي، الأدوار، المستخدمون التجريبيون).
/// سلسلة الاتصال تُقرأ من متغير البيئة SMARTREP_TEST_DB، وإلا تُستخدم نسخة SQL Server المحلية.
/// </summary>
public sealed class SmartRepApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminUser = "admin";
    public const string Password = "Test-Passw0rd-2026";

    private static readonly string ConnectionString =
        Environment.GetEnvironmentVariable("SMARTREP_TEST_DB")
        ?? "Server=.;Database=SmartRep_Tests;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=False";

    /// <summary>سلسلة اتصال قاعدة الاختبار، لاختبارات تفحص بنية القاعدة نفسها (الأوصاف والقيود).</summary>
    public static string DatabaseConnectionString => ConnectionString;

    /// <summary>مجالات الـ ERP التي يخدمها المحاكي في الاختبارات حتى الآن (تُضاف مع كل وحدة).</summary>
    private static readonly string[] SimulatedSystems = [SourceSystems.Accounting, SourceSystems.Sales];

    /// <summary>محاكي نظام الـ ERP الذي يتصل به الخادم في الاختبارات (المحاسبة: الشركة والفروع؛ المبيعات: المناديب).</summary>
    public CompanySimulatorFactory Simulator { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // بيئة التطوير لتفعيل زرع المستخدمين التجريبيين
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Database", ConnectionString);
        builder.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-at-least-32-bytes!!");
        builder.UseSetting("Seed:MigrateOnStartup", "true");
        builder.UseSetting("Seed:AdminPassword", Password);
        builder.UseSetting("Seed:DemoPassword", Password);

        // بيانات العرض ليست من مسار تشغيل الخادم (المرحلة 0.5): تُزرع بزارع أداة SmartRep.DemoData نفسه، فتبدأ الاختبارات
        // من الشركة التجريبية الكاملة كما يبنيها المطور محلياً
        builder.ConfigureTestServices(services =>
        {
            services.AddDemoData();
            foreach (var system in SimulatedSystems)
            {
                services.AddHttpClient(HttpCompanySystemsClient.ClientName(system))
                    .ConfigurePrimaryHttpMessageHandler(() => Simulator.Server.CreateHandler());
            }
        });
        builder.UseSetting("Demo:SimulateField", "false");
        builder.UseSetting("RateLimiting:AuthPermitLimit", "1000");

        // ERP غير متاح في الاختبارات (منفذ مغلق): الدفع يفشل دائماً فتبقى الدفعات معلّقة، ويُختبر السحب بالمفتاح بثبات
        builder.UseSetting("Erp:BaseUrl", "http://127.0.0.1:9/");

        // مجال المحاسبة في الـ ERP هو المحاكي الحقيقي داخل العملية (ADR-0007): الشركة والفروع تصل بالمزامنة كما في الإنتاج.
        // بقية المجالات غير مضبوطة بعد (تُضبط مع وحداتها)، فلا إرسال حقيقي يتسابق مع الاختبارات. ومحرك المزامنة نفسه
        // يُختبر بمحوّل وهمي في خادم مستقل (CompanySystemsTests)
        foreach (var system in new[] { SourceSystems.Hr, SourceSystems.Inventory, SourceSystems.Crm })
        {
            builder.UseSetting($"CompanySystems:{system}:BaseUrl", string.Empty);
        }

        foreach (var system in SimulatedSystems)
        {
            builder.UseSetting($"CompanySystems:{system}:BaseUrl", CompanySimulatorFactory.BaseUrl(system));
            builder.UseSetting($"CompanySystems:{system}:ApiKey", CompanySimulatorFactory.ApiKey);
        }

        // سجلات أهدأ أثناء الاختبار: نخفي نصوص SQL ونُبقي التحذيرات والأخطاء
        builder.UseSetting("Serilog:MinimumLevel:Override:Microsoft.EntityFrameworkCore.Database.Command", "Warning");
    }

    public async ValueTask InitializeAsync()
    {
        // حذف قاعدة الاختبار القديمة إن وجدت
        var csb = new SqlConnectionStringBuilder(ConnectionString);
        var database = csb.InitialCatalog;
        csb.InitialCatalog = "master";

        await using var connection = new SqlConnection(csb.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            IF DB_ID(N'{database}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{database}];
            END
            """;
        await command.ExecuteNonQueryAsync();

        // إنشاء الخادم يطبّق الـ Migrations والزرع
        _ = Server;
    }

    public new async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Simulator.DisposeAsync();
    }

    /// <summary>عميل HTTP مسجّل دخوله كمستخدم معيّن (يستخدم مسار الهاتف ليستلم توكن التجديد في الجسم).</summary>
    public async Task<HttpClient> CreateClientForAsync(string userName)
    {
        var client = CreateClient();
        var login = await LoginAsync(client, userName, Password, "android");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    public static async Task<LoginResult> LoginAsync(HttpClient client, string userName, string password, string platform, string deviceId = "test-device")
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            userName,
            password,
            deviceId,
            deviceName = "Integration Test",
            platform,
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<LoginResult>())!;
    }
}

public sealed record LoginResult(string AccessToken, string? RefreshToken, UserInfo User);

/// <summary>المستخدم كما يعيده الدخول، مع نطاقه (لاختبارات النطاق).</summary>
public sealed record UserInfo(
    Guid Id, string UserName, IReadOnlyList<string> Roles, IReadOnlyList<string> Permissions, string ScopeLevel,
    Guid? CompanyId = null, Guid? BranchId = null, Guid? TeamId = null, Guid? WarehouseId = null);

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<SmartRepApiFactory>
{
    public const string Name = "api";
}
