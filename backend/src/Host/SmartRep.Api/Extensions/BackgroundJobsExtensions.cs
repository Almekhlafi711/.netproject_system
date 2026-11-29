using Hangfire;
using Hangfire.SqlServer;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Api.Extensions;

/// <summary>
/// المهام المجدولة بـ Hangfire (التخزين في نفس قاعدة SQL Server تحت schema: hangfire).
/// تُستخدم للمهام الدورية: التنظيف، التصعيد الآلي للاعتمادات، التنبؤ الدوري، أرشفة نقاط GPS.
/// أما معالجة الـ Outbox فتتم بخدمات خلفية (BackgroundService) لأنها تعمل كل بضع ثوانٍ.
/// </summary>
internal static class BackgroundJobsExtensions
{
    public static IServiceCollection AddBackgroundJobs(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(PersistenceExtensions.ConnectionStringName);

        services.AddHangfire(config => config
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UseSqlServerStorage(connectionString, new SqlServerStorageOptions
            {
                SchemaName = "hangfire",
                PrepareSchemaIfNecessary = true,
            }));

        services.AddHangfireServer(options => options.WorkerCount = 2);
        return services;
    }
}
