using System.Threading.RateLimiting;
using Hangfire;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmartRep.Application.Abstractions;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.Integration.Application.CompanySystems;
using SmartRep.Integration.Application.Erp;
using SmartRep.Integration.Application.Outbound;
using SmartRep.Integration.Application.Sync;
using SmartRep.Integration.Infrastructure.CompanySystems;
using SmartRep.Integration.Infrastructure.Erp;
using SmartRep.Integration.Infrastructure.Jobs;
using SmartRep.Integration.Infrastructure.Persistence;
using SmartRep.Integration.Infrastructure.Security;
using SmartRep.Integration.Presentation;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.Integration.Infrastructure;

/// <summary>تسجيل وحدة التكامل (FR-42): محوّل ERP بمرونة قياسية، والتصدير الدفعي الليلي، ومصادقة العملاء الخارجيين بالمفتاح.</summary>
public sealed class IntegrationModule : IModule
{
    public string Name => IntegrationDbContext.SchemaName;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<IntegrationDbContext>(configuration, IntegrationDbContext.SchemaName);
        services.AddScoped<IIntegrationDbContext>(sp => sp.GetRequiredService<IntegrationDbContext>());
        services.AddApplicationHandlers(Application.AssemblyReference.Assembly);

        services.AddOptions<ErpOptions>().Bind(configuration.GetSection(ErpOptions.SectionName))
            .Validate(
                o => o.BaseUrl is { IsAbsoluteUri: true, Scheme: "http" or "https" },
                "Erp:BaseUrl يجب أن يكون عنواناً مطلقاً يبدأ بـ http أو https.")
            .ValidateOnStart();

        // عميل HTTP مُدار (يعيد استخدام الاتصالات) مع مرونة قياسية:
        // إعادة المحاولة بتأخير متزايد، قاطع دائرة يوقف الطلبات مؤقتاً إن تعطّل ERP، ومهلة لكل محاولة
        services.AddHttpClient<IErpConnector, HttpErpConnector>((sp, client) =>
            {
                var options = sp.GetRequiredService<IOptions<ErpOptions>>().Value;
                client.BaseAddress = options.BaseUrl;
                client.DefaultRequestHeaders.Add("X-Api-Key", options.ApiKey);
            })
            .AddStandardResilienceHandler();

        services.AddScoped<ErpExporter>();

        RegisterCompanySystems(services, configuration);

        // العملاء الخارجيون: مخطط مصادقة بالمفتاح لا يمس جلسات المستخدمين، وحد 120 طلباً في الدقيقة لكل عميل
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ExternalApi.Scheme, null);
        services.Configure<RateLimiterOptions>(options => options.AddPolicy(ExternalApi.RateLimitPolicy, context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst(ExternalApi.ClientIdClaim)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })));
    }

    /// <summary>
    /// المهام المجدولة: التصدير الليلي السابق (BR-21)، ومسار لكل نوع بيانات وارد بجدوله، والمرسِل كل دقيقة.
    /// </summary>
    public void ConfigureJobs(IRecurringJobManager jobs)
    {
        jobs.AddOrUpdate<ErpExporter>("erp-export", exporter => exporter.RunNightlyAsync(CancellationToken.None), "45 22 * * *");

        foreach (var feed in SyncFeedCatalog.All)
        {
            var name = feed.Name;
            jobs.AddOrUpdate<IntegrationJobs>($"sync:{name}", j => j.RunFeedAsync(name, CancellationToken.None), feed.Cron);
        }

        jobs.AddOrUpdate<IntegrationJobs>("outbound-dispatch", j => j.DispatchOutboundAsync(CancellationToken.None), Cron.Minutely());
    }

    /// <summary>
    /// أنظمة الشركة (ADR-0004): عميل HTTP مُدار لكل نظام بعنوانه ومفتاحه ومرونة قياسية، والمنسّق والطابور والمرسِل،
    /// ومسارات المزامنة المعرّفة في الكتالوج.
    /// </summary>
    private static void RegisterCompanySystems(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(CompanySystemsOptions.SectionName);
        services.Configure<CompanySystemsOptions>(options =>
        {
            foreach (var system in section.GetChildren())
            {
                options.Systems[system.Key] = system.Get<CompanySystemEndpoint>() ?? new CompanySystemEndpoint();
            }
        });
        services.AddOptions<CompanySystemsOptions>().ValidateOnStart();
        services.AddSingleton<IValidateOptions<CompanySystemsOptions>, CompanySystemsOptionsValidator>();

        foreach (var system in SourceSystems.All)
        {
            services.AddHttpClient(HttpCompanySystemsClient.ClientName(system), (sp, client) =>
                {
                    if (sp.GetRequiredService<IOptions<CompanySystemsOptions>>().Value.Systems.TryGetValue(system, out var endpoint))
                    {
                        client.BaseAddress = endpoint.BaseUrl;
                        if (!string.IsNullOrEmpty(endpoint.ApiKey))
                        {
                            client.DefaultRequestHeaders.Add(HttpCompanySystemsClient.ApiKeyHeader, endpoint.ApiKey);
                        }
                    }
                })
                .AddStandardResilienceHandler();
        }

        services.AddSingleton<ICompanySystemsClient, HttpCompanySystemsClient>();
        foreach (var feed in SyncFeedCatalog.All)
        {
            services.AddSingleton(feed);
        }

        services.AddScoped<SyncOrchestrator>();
        services.AddScoped<OutboundDispatcher>();
        services.AddScoped<IOutboundQueue, OutboundQueue>();
        services.AddScoped<IntegrationJobs>();
        services.AddScoped<ISyncJobScheduler, HangfireSyncScheduler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => IntegrationEndpoints.Map(app);
}
