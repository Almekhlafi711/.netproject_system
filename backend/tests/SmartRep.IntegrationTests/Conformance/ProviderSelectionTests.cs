using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Integration.Application.CompanySystems;
using SmartRep.Integration.Infrastructure.CompanySystems;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.IntegrationTests.Conformance;

/// <summary>
/// F0.7: المحوّل وطريقة المصادقة لكل نظام من الإعداد لا من الكود. لا تحتاج قاعدة بيانات ولا خادماً.
/// </summary>
public sealed class ProviderSelectionTests
{
    private const string Recording = "recording";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EachSystem_IsServedByTheAdapterChosenInConfiguration()
    {
        await using var services = PlatformCompanySystems.Build(
            new Dictionary<string, string?>
            {
                [PlatformCompanySystems.Key(SourceSystems.Accounting, "Provider")] = Recording,
                [PlatformCompanySystems.Key(SourceSystems.Accounting, "BaseUrl")] = "https://erp.example.com/accounting/v1/",
                [PlatformCompanySystems.Key(SourceSystems.Accounting, "ApiKey")] = "key",
                [PlatformCompanySystems.Key(SourceSystems.Inventory, "BaseUrl")] = "https://erp.example.com/inventory/v1/",
                [PlatformCompanySystems.Key(SourceSystems.Inventory, "ApiKey")] = "key",
            },
            s => s.AddCompanySystemProvider<RecordingAdapter>(new CompanySystemProvider(Recording, [CompanySystemAuth.ApiKey])));
        var router = Assert.IsType<CompanySystemsRouter>(services.GetRequiredService<ICompanySystemsClient>());
        var recording = Assert.IsType<RecordingAdapter>(services.GetRequiredKeyedService<ICompanySystemsClient>(Recording));

        await router.CheckAsync(SourceSystems.Accounting, Cancellation);
        await router.GetChangesAsync<TestRecord>(SourceSystems.Accounting, "branches", new ChangeQuery(null, null, 10), Cancellation);
        var inventoryConfigured = router.IsConfigured(SourceSystems.Inventory);

        Assert.Equal(Recording, router.ProviderOf(SourceSystems.Accounting));
        Assert.Equal(HttpCompanySystemsClient.ProviderName, router.ProviderOf(SourceSystems.Inventory));
        Assert.Equal(HttpCompanySystemsClient.ProviderName, router.ProviderOf(SourceSystems.Crm));
        Assert.Equal(["check accounting", "changes accounting/branches"], recording.Calls);
        Assert.True(inventoryConfigured);
    }

    [Fact]
    public void UnregisteredProvider_StopsStartup_NamingTheKey()
    {
        var error = Assert.Throws<OptionsValidationException>(() => PlatformCompanySystems.Build(new Dictionary<string, string?>
        {
            [PlatformCompanySystems.Key(SourceSystems.Accounting, "Provider")] = "sap",
        }));

        Assert.Contains("CompanySystems:accounting:Provider «sap»", error.Message);
    }

    [Theory]
    [InlineData("ApiKey", null, "X-Api-Key", "key")]
    [InlineData("ApiKey", "X-Company-Key", "X-Company-Key", "key")]
    [InlineData("Bearer", null, "Authorization", "Bearer key")]
    public async Task TheKey_IsSentTheWayTheSystemIsConfigured(string auth, string? header, string expectedHeader, string expectedValue)
    {
        var requests = new List<HttpRequestMessage>();
        var settings = new Dictionary<string, string?>
        {
            [PlatformCompanySystems.Key(SourceSystems.Accounting, "BaseUrl")] = "https://erp.example.com/accounting/v1/",
            [PlatformCompanySystems.Key(SourceSystems.Accounting, "ApiKey")] = "key",
            [PlatformCompanySystems.Key(SourceSystems.Accounting, "Auth")] = auth,
        };
        if (header is not null)
        {
            settings[PlatformCompanySystems.Key(SourceSystems.Accounting, "ApiKeyHeader")] = header;
        }

        await using var services = PlatformCompanySystems.Build(settings, s =>
            s.AddHttpClient(HttpCompanySystemsClient.ClientName(SourceSystems.Accounting))
                .ConfigurePrimaryHttpMessageHandler(() => new CapturingHandler(requests)));

        var health = await services.GetRequiredService<ICompanySystemsClient>().CheckAsync(SourceSystems.Accounting, Cancellation);

        Assert.True(health.Reachable);
        var request = Assert.Single(requests);
        Assert.Equal(new Uri("https://erp.example.com/accounting/v1/ping"), request.RequestUri);
        Assert.Equal(expectedValue, Assert.Single(request.Headers.GetValues(expectedHeader)));
        var keyHeaders = request.Headers.Where(h => h.Value.Any(v => v.Contains("key", StringComparison.Ordinal))).Select(h => h.Key);
        Assert.Equal([expectedHeader], keyHeaders);
    }

    private sealed record TestRecord : ExternalRecord;

    /// <summary>محوّل يسجّل ما طُلب منه، ليُعرف أي محوّل خدم كل نظام.</summary>
    private sealed class RecordingAdapter : ICompanySystemsClient
    {
        public List<string> Calls { get; } = [];

        public bool IsConfigured(string system) => true;

        public Task<ChangePage<TRecord>> GetChangesAsync<TRecord>(string system, string resource, ChangeQuery query, CancellationToken cancellationToken)
            where TRecord : ExternalRecord
        {
            Calls.Add($"changes {system}/{resource}");
            return Task.FromResult(new ChangePage<TRecord>([], null));
        }

        public Task<SendOutcome> SendAsync(string system, string path, Guid idempotencyKey, string payloadJson, CancellationToken cancellationToken)
        {
            Calls.Add($"send {system}/{path}");
            return Task.FromResult(SendOutcome.Accepted("R-1"));
        }

        public Task<SystemHealth> CheckAsync(string system, CancellationToken cancellationToken)
        {
            Calls.Add($"check {system}");
            return Task.FromResult(new SystemHealth(system, true, true, 1, null));
        }
    }

    /// <summary>نظام يرد 200 على كل شيء ويحفظ الطلبات كما وصلت (بعد سلسلة المرونة والمصادقة).</summary>
    private sealed class CapturingHandler(List<HttpRequestMessage> requests) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
