using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmartRep.Integration.Application.CompanySystems;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.Integration.Infrastructure.CompanySystems;

/// <summary>
/// تسجيل الاتصال بأنظمة الشركة (ADR-0004، F0.7): الإعدادات وفحصها عند بدء التشغيل، والمحوّلات المسجّلة بأسمائها، والموجّه
/// الذي يختار لكل نظام محوّله من الإعداد. تستخدمه وحدة التكامل، واختبارات التوافق لتبني المنفذ كما تبنيه المنصة.
/// </summary>
public static class CompanySystemsRegistration
{
    /// <summary>الإعدادات من <paramref name="section"/> (قسم <c>CompanySystems</c>، كل فرع فيه نظام)، والمحوّل <c>http-v1</c>.</summary>
    public static IServiceCollection AddCompanySystems(this IServiceCollection services, IConfiguration section)
    {
        services.Configure<CompanySystemsOptions>(options =>
        {
            foreach (var system in section.GetChildren())
            {
                options.Systems[system.Key] = system.Get<CompanySystemEndpoint>() ?? new CompanySystemEndpoint();
            }
        });
        services.AddOptions<CompanySystemsOptions>().ValidateOnStart();
        services.AddSingleton<IValidateOptions<CompanySystemsOptions>, CompanySystemsOptionsValidator>();
        services.AddSingleton<ICompanySystemsClient, CompanySystemsRouter>();

        services.AddCompanySystemProvider<HttpCompanySystemsClient>(HttpCompanySystemsClient.Provider);

        // عميل HTTP مُدار لكل نظام بعنوانه ومصادقته، ومرونة قياسية: مهلة لكل محاولة، وإعادة بتأخير متزايد، وقاطع دائرة
        foreach (var system in SourceSystems.All)
        {
            services.AddHttpClient(HttpCompanySystemsClient.ClientName(system), (sp, client) =>
                {
                    if (sp.GetRequiredService<IOptions<CompanySystemsOptions>>().Value.Systems.TryGetValue(system, out var endpoint))
                    {
                        client.BaseAddress = endpoint.BaseUrl;
                        CompanySystemAuth.Apply(client, endpoint);
                    }
                })
                .AddStandardResilienceHandler();
        }

        return services;
    }

    /// <summary>
    /// يسجّل محوّلاً باسمه فيصبح قابلاً للاختيار في الإعداد. المحوّل الجديد يجتاز اختبارات التوافق
    /// (<c>CompanySystemConformance</c>) بهدف يضبطه قبل أن يُستخدم.
    /// </summary>
    public static IServiceCollection AddCompanySystemProvider<TAdapter>(this IServiceCollection services, CompanySystemProvider provider)
        where TAdapter : class, ICompanySystemsClient
    {
        services.AddSingleton(provider);
        services.AddKeyedSingleton<ICompanySystemsClient, TAdapter>(provider.Name);
        return services;
    }
}
