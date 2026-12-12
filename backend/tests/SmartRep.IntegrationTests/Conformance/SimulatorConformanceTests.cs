extern alias simulator;

using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Application.Abstractions.Integration.Contracts;
using SmartRep.Integration.Application.CompanySystems;
using SmartRep.Integration.Application.Sync;
using SmartRep.Integration.Infrastructure.CompanySystems;
using SmartRep.IntegrationTests.Infrastructure;
using SmartRep.SharedKernel.Integration;
using simulator::SmartRep.CompanySimulator.Systems.Accounting;

namespace SmartRep.IntegrationTests.Conformance;

/// <summary>
/// المحاكي هدفاً لاختبارات التوافق (F0.7): محوّل <c>http-v1</c> مختاراً في الإعداد بطريقة مصادقة مضبوطة، وكل الأنظمة على
/// المحاكي إلا <c>hr</c> (غير مضبوط). محاكٍ مستقل لكل هدف، فتعديلاته لا تمس غيره من الاختبارات.
/// </summary>
public abstract class SimulatorTarget(string auth) : ConformanceTarget
{
    // المحاكي يبدأ بلا ذمم (F7.5)؛ ومسار الأرصدة يحتاج سجلاً ليُختبر، كما تُدخل الشركة رصيد عميل في الـ ERP
    private readonly CompanySimulatorFactory _simulator = WithReceivable(new CompanySimulatorFactory());

    public override string UnconfiguredSystem => SourceSystems.Hr;

    public override IReadOnlyDictionary<string, FeedHooks> Feeds => new Dictionary<string, FeedHooks>(StringComparer.Ordinal)
    {
        [SyncFeedCatalog.Names.Company] = new(
            _ => Task.FromResult(Accounting.ChangeCompany(null, Accounting.Company.Name + " (معدّل)", null).ExternalId),
            Deactivate: null),
        [SyncFeedCatalog.Names.Branches] = new(
            _ => Task.FromResult(Accounting.Change("ADN", new BranchChange("فرع عدن - المعلا", null, null))!.ExternalId),
            _ => Task.FromResult(Accounting.Change("TAZ", new BranchChange(null, null, IsActive: false))!.ExternalId)),

        // ما يفعله موظفو الشركة في الـ ERP، عبر مسارات المحاكاة نفسها التي يستخدمها العرض
        [SyncFeedCatalog.Names.ProductCategories] = new(
            Control("inventory/product-categories/SNACK", new { name = "حلويات ومقرمشات" }),
            Control("inventory/product-categories/HOME", new { isActive = false })),
        [SyncFeedCatalog.Names.Products] = new(
            Control("inventory/products/BEV-002", new { unitCost = 2150m }),
            Control("inventory/products/HOM-003", new { isActive = false })),
        [SyncFeedCatalog.Names.PriceLists] = new(
            Control("sales/price-lists/RTL/prices/BEV-001", new { price = 2100m }),
            Control("sales/price-lists/SPM", new { isActive = false })),
        [SyncFeedCatalog.Names.Customers] = new(
            Control("crm/customers/C-00002", new { creditLimit = 300_000m }),
            Control("crm/customers/C-00003", new { isActive = false })),
        [SyncFeedCatalog.Names.Partners] = new(
            Control("crm/partners/D-0001", new { tradeDiscountPercent = 8m }),
            Control("crm/partners/A-0001", new { isActive = false })),

        // الرصيد لا يُعطَّل: يتغيّر أو يصير صفراً
        [SyncFeedCatalog.Names.Receivables] = new(
            Control("accounting/receivables/5002", new { balance = 98_000m }),
            Deactivate: null),
    };

    public override IReadOnlyDictionary<string, SendHooks> Sends => new Dictionary<string, SendHooks>(StringComparer.Ordinal)
    {
        [OutboundResources.CustomerRequests.Name] = new(
            () => new CustomerCreationRequest { Name = $"بقالة جديدة {Guid.NewGuid():N}"[..20], Phone = "773000111", City = "صنعاء", BranchCode = "HQ" },
            () => new CustomerCreationRequest { Name = "عميل لفرع غير موجود", BranchCode = "NO-SUCH-BRANCH" },
            CustomersCreatedBy),
    };

    private AccountingStore Accounting => _simulator.Accounting;

    private static CompanySimulatorFactory WithReceivable(CompanySimulatorFactory simulator)
    {
        simulator.Receivables.Change("5001", new ReceivableChange(125_000m, Unavailable: null));
        return simulator;
    }

    /// <summary>تعديل عبر مسارات المحاكاة (<c>PUT /simulator/...</c>)، ويعيد المعرّف الخارجي للسجل المعدَّل.</summary>
    private Func<CancellationToken, Task<string>> Control(string path, object change) => async ct =>
    {
        using var client = _simulator.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", CompanySimulatorFactory.ApiKey);
        using var response = await client.PutAsJsonAsync(new Uri($"/simulator/{path}", UriKind.Relative), change, ct);
        Assert.True(response.IsSuccessStatusCode, $"PUT /simulator/{path}: {(int)response.StatusCode}");
        return (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("externalId").GetString()!;
    };

    /// <summary>العملاء الذين عادوا في مسار العملاء حاملين مفتاح الطلب: الطلب يصير عميلاً واحداً مهما تكرر.</summary>
    private async Task<int> CustomersCreatedBy(Guid key, CancellationToken ct)
    {
        var feed = SyncFeedCatalog.Contract.Single(f => f.Name == SyncFeedCatalog.Names.Customers);
        var count = 0;
        string? cursor = null;
        do
        {
            var page = await feed.FetchPageAsync(Client, new ChangeQuery(null, cursor, 1000), ct);
            count += page.Items.OfType<CustomerRecord>().Count(c => c.RequestId == key.ToString());
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        return count;
    }

    protected override IReadOnlyDictionary<string, string?> Settings(bool validCredentials)
    {
        var settings = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var system in SourceSystems.All)
        {
            settings[PlatformCompanySystems.Key(system, "Provider")] = HttpCompanySystemsClient.ProviderName;
            settings[PlatformCompanySystems.Key(system, "BaseUrl")] = system == UnconfiguredSystem ? string.Empty : CompanySimulatorFactory.BaseUrl(system);
            settings[PlatformCompanySystems.Key(system, "Auth")] = auth;
            settings[PlatformCompanySystems.Key(system, "ApiKey")] = validCredentials ? CompanySimulatorFactory.ApiKey : "wrong-key";
        }

        return settings;
    }

    /// <summary>طلبات المحوّل تصل إلى المحاكي في الذاكرة، بعد سلسلة المرونة والمصادقة نفسها.</summary>
    protected override void ConfigureServices(IServiceCollection services)
    {
        foreach (var system in SourceSystems.All)
        {
            services.AddHttpClient(HttpCompanySystemsClient.ClientName(system)).ConfigurePrimaryHttpMessageHandler(() => _simulator.Server.CreateHandler());
        }
    }

    protected override async ValueTask DisposeAsyncCore()
    {
        await base.DisposeAsyncCore();
        await _simulator.DisposeAsync();
    }
}

/// <summary>المفتاح في الرأس <c>X-Api-Key</c> (الافتراضي).</summary>
public sealed class SimulatorApiKeyTarget() : SimulatorTarget(CompanySystemAuth.ApiKey);

/// <summary>المفتاح في <c>Authorization: Bearer</c>.</summary>
public sealed class SimulatorBearerTarget() : SimulatorTarget(CompanySystemAuth.Bearer);

public sealed class SimulatorApiKeyConformanceTests(SimulatorApiKeyTarget target) : CompanySystemConformance<SimulatorApiKeyTarget>(target);

public sealed class SimulatorBearerConformanceTests(SimulatorBearerTarget target) : CompanySystemConformance<SimulatorBearerTarget>(target);
