using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Api.Extensions;

/// <summary>
/// المراقبة (Observability): السجلات (Serilog)، والتتبع والمقاييس (OpenTelemetry)، وفحوص الصحة.
/// الهدف: عند أي مشكلة في الإنتاج نعرف ماذا حدث وأين ولمن، دون الدخول للخادم.
/// </summary>
internal static class ObservabilityExtensions
{
    public static IServiceCollection AddObservability(this IServiceCollection services, IConfiguration configuration)
    {
        var otlpEndpoint = configuration["OpenTelemetry:OtlpEndpoint"];

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService("SmartRep.Api"))
            .WithTracing(tracing =>
            {
                tracing.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation();
                if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                {
                    tracing.AddOtlpExporter(o => o.Endpoint = new Uri(otlpEndpoint));
                }
            })
            .WithMetrics(metrics =>
            {
                metrics.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation();
                if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                {
                    metrics.AddOtlpExporter(o => o.Endpoint = new Uri(otlpEndpoint));
                }
            });

        // فحص الصحة: يستخدمه موازن الأحمال أو أداة المراقبة لمعرفة أن الخادم وقاعدة البيانات يعملان
        services.AddHealthChecks()
            .AddSqlServer(
                configuration.GetConnectionString(PersistenceExtensions.ConnectionStringName) ?? string.Empty,
                name: "database",
                tags: ["ready"]);

        return services;
    }
}
