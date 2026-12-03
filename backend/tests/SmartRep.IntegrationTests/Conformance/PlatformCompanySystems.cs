using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmartRep.Integration.Infrastructure.CompanySystems;

namespace SmartRep.IntegrationTests.Conformance;

/// <summary>
/// المنفذ إلى أنظمة الشركة مبنياً كما تبنيه المنصة (<see cref="CompanySystemsRegistration.AddCompanySystems"/>) من إعداد
/// <c>CompanySystems</c> في الذاكرة، دون الخادم ولا قاعدة البيانات. الإعداد يُفحص فور البناء كما عند بدء التشغيل.
/// </summary>
public static class PlatformCompanySystems
{
    public static string Key(string system, string setting) => $"{CompanySystemsOptions.SectionName}:{system}:{setting}";

    /// <param name="settings">مفاتيح بصيغة <see cref="Key"/>.</param>
    /// <param name="configure">ما يضيفه الاختبار: توجيه HTTP إلى معالج في الذاكرة، أو محوّل آخر.</param>
    public static ServiceProvider Build(IReadOnlyDictionary<string, string?> settings, Action<IServiceCollection>? configure = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection().AddLogging();
        services.AddCompanySystems(configuration.GetSection(CompanySystemsOptions.SectionName));
        configure?.Invoke(services);

        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        try
        {
            _ = provider.GetRequiredService<IOptions<CompanySystemsOptions>>().Value;
            return provider;
        }
        catch
        {
            provider.Dispose();
            throw;
        }
    }
}
