using System.Threading.RateLimiting;
using Hangfire;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmartRep.Application.Abstractions;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.Integration.Application.Erp;
using SmartRep.Integration.Infrastructure.Erp;
using SmartRep.Integration.Infrastructure.Persistence;
using SmartRep.Integration.Infrastructure.Security;
using SmartRep.Integration.Presentation;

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

        services.AddOptions<ErpOptions>().Bind(configuration.GetSection(ErpOptions.SectionName));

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

        // العملاء الخارجيون: مخطط مصادقة بالمفتاح لا يمس جلسات المستخدمين، وحد 120 طلباً في الدقيقة لكل عميل
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ExternalApi.Scheme, null);
        services.Configure<RateLimiterOptions>(options => options.AddPolicy(ExternalApi.RateLimitPolicy, context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst(ExternalApi.ClientIdClaim)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })));
    }

    /// <summary>بعد إقفال الأيام وتحليل الربحية: تصدير أمس لكل فرع وإعادة المتعثر (BR-21).</summary>
    public void ConfigureJobs(IRecurringJobManager jobs) =>
        jobs.AddOrUpdate<ErpExporter>("erp-export", exporter => exporter.RunNightlyAsync(CancellationToken.None), "45 22 * * *");

    public void MapEndpoints(IEndpointRouteBuilder app) => IntegrationEndpoints.Map(app);
}
