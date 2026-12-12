using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Integration.Application.CompanySystems;

namespace SmartRep.Integration.Infrastructure.CompanySystems;

/// <summary>
/// المنفذ إلى أنظمة الشركة كما تراه المنصة (F0.7): يوجّه كل طلب إلى المحوّل المضبوط لنظامه في الإعداد
/// (<see cref="CompanySystemEndpoint.Provider"/>)، فيمكن أن يكون المحاسبة على محوّل والمخزون على آخر. المحوّلات خدمات
/// مسجّلة بأسمائها، وما سواها في المنصة (المزامنة، المرسِل، لوحة التكامل) لا يعرف أيها يعمل.
/// </summary>
public sealed class CompanySystemsRouter(
    IServiceProvider services, IOptions<CompanySystemsOptions> options, IEnumerable<CompanySystemProvider> providers) : ICompanySystemsClient
{
    private readonly Dictionary<string, CompanySystemProvider> _providers =
        providers.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);

    public bool IsConfigured(string system) => Adapter(system).IsConfigured(system);

    public Task<ChangePage<TRecord>> GetChangesAsync<TRecord>(string system, string resource, ChangeQuery query, CancellationToken cancellationToken)
        where TRecord : ExternalRecord =>
        Adapter(system).GetChangesAsync<TRecord>(system, resource, query, cancellationToken);

    public Task<SendOutcome> SendAsync(string system, string path, Guid idempotencyKey, string payloadJson, CancellationToken cancellationToken) =>
        Adapter(system).SendAsync(system, path, idempotencyKey, payloadJson, cancellationToken);

    public Task<SystemHealth> CheckAsync(string system, CancellationToken cancellationToken) =>
        Adapter(system).CheckAsync(system, cancellationToken);

    public Task<TResponse> GetAsync<TResponse>(string system, string path, CancellationToken cancellationToken)
        where TResponse : class =>
        Adapter(system).GetAsync<TResponse>(system, path, cancellationToken);

    /// <summary>اسم المحوّل المسجَّل لنظام. النظام غير المذكور في الإعداد على المحوّل الافتراضي.</summary>
    public string ProviderOf(string system)
    {
        var name = options.Value.Systems.TryGetValue(system, out var endpoint) ? endpoint.Provider : HttpCompanySystemsClient.ProviderName;

        // الاسم مفحوص عند بدء التشغيل (CompanySystemsOptionsValidator)، فلا يصل إلى هنا اسم غير مسجَّل
        return _providers.TryGetValue(name, out var provider)
            ? provider.Name
            : throw new InvalidOperationException($"{CompanySystemsOptions.SectionName}:{system}:Provider «{name}» غير مسجَّل.");
    }

    private ICompanySystemsClient Adapter(string system) => services.GetRequiredKeyedService<ICompanySystemsClient>(ProviderOf(system));
}
