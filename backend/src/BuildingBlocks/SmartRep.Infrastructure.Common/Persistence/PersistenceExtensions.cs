using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Infrastructure.Common.Persistence.Interceptors;
using SmartRep.Infrastructure.Common.Persistence.Outbox;

namespace SmartRep.Infrastructure.Common.Persistence;

public static class PersistenceExtensions
{
    /// <summary>اسم سلسلة الاتصال في الإعدادات. القيمة الفعلية في user-secrets أو متغيرات البيئة، لا في الملفات.</summary>
    public const string ConnectionStringName = "Database";

    /// <summary>
    /// يسجّل DbContext وحدة بإعدادات موحدة:
    /// SQL Server + دعم الجغرافيا، جدول تاريخ الـ Migrations داخل schema الوحدة،
    /// إعادة المحاولة عند الأخطاء المؤقتة، والـ Interceptors بالترتيب الصحيح،
    /// ومعالج Outbox خاص بالوحدة يعمل في الخلفية.
    /// </summary>
    public static IServiceCollection AddModuleDbContext<TContext>(
        this IServiceCollection services,
        IConfiguration configuration,
        string schema)
        where TContext : DbContext, IModuleDbContext
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException($"سلسلة الاتصال '{ConnectionStringName}' غير مضبوطة.");

        services.AddDbContext<TContext>((sp, options) =>
        {
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsHistoryTable("__EFMigrationsHistory", schema);
                sql.UseNetTopologySuite();
                sql.EnableRetryOnFailure(maxRetryCount: 3);
            });

            // الترتيب مهم: نملأ حقول التدقيق ونحوّل الحذف أولاً، ثم نسجّل الأثر، ثم نجمع الأحداث
            options.AddInterceptors(
                sp.GetRequiredService<AuditableEntityInterceptor>(),
                sp.GetRequiredService<AuditTrailInterceptor>(),
                sp.GetRequiredService<InsertOutboxMessagesInterceptor>(),
                sp.GetRequiredService<SessionContextInterceptor>());
        });

        services.AddScoped<OutboxProcessor<TContext>>();
        services.AddHostedService<OutboxBackgroundService<TContext>>();
        return services;
    }
}
