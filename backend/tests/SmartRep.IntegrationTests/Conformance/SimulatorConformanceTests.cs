extern alias simulator;

using Microsoft.Extensions.DependencyInjection;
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
    private readonly CompanySimulatorFactory _simulator = new();

    public override string UnconfiguredSystem => SourceSystems.Hr;

    public override IReadOnlyDictionary<string, FeedHooks> Feeds => new Dictionary<string, FeedHooks>(StringComparer.Ordinal)
    {
        [SyncFeedCatalog.Names.Company] = new(
            _ => Task.FromResult(Accounting.ChangeCompany(null, Accounting.Company.Name + " (معدّل)", null).ExternalId),
            Deactivate: null),
        [SyncFeedCatalog.Names.Branches] = new(
            _ => Task.FromResult(Accounting.Change("ADN", new BranchChange("فرع عدن - المعلا", null, null))!.ExternalId),
            _ => Task.FromResult(Accounting.Change("TAZ", new BranchChange(null, null, IsActive: false))!.ExternalId)),
    };

    private AccountingStore Accounting => _simulator.Accounting;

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
