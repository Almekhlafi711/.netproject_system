using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmartRep.Application.Abstractions.Auditing;
using SmartRep.Application.Abstractions.Files;
using SmartRep.Infrastructure.Common.Files;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Infrastructure.Common.Persistence.Auditing;
using SmartRep.Infrastructure.Common.Persistence.Interceptors;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;

namespace SmartRep.Infrastructure.Common;

public static class DependencyInjection
{
    /// <summary>يسجّل الخدمات التقنية المشتركة بين كل الوحدات.</summary>
    public static IServiceCollection AddInfrastructureCommon(this IServiceCollection services, IConfiguration configuration)
    {
        // الوقت عبر TimeProvider (لا DateTime.UtcNow مباشرة) حتى يمكن تثبيته في الاختبارات
        services.AddSingleton(TimeProvider.System);

        services.AddHttpContextAccessor();

        // مخزن الملفات (المرفقات)
        services.AddOptions<FileStorageOptions>().Bind(configuration.GetSection(FileStorageOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<FileStorageOptions>, FileStorageOptionsValidator>();

        // سلسلة اتصال القاعدة تُفحص عند بدء التشغيل مع بقية الإعدادات
        DatabaseOptions.Register(services, configuration);
        services.AddSingleton<IFileStorage, LocalFileStorage>();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();

        // سجل التدقيق: المنفّذ المفروض على النطاق (المزامنة مثلاً)، وكاتب السطور للمعترض وللعمليات الجماعية
        services.AddScoped<AuditActor>();
        services.AddScoped<AuditTrail>();
        services.AddScoped<IAuditTrail>(sp => sp.GetRequiredService<AuditTrail>());

        // الـ Interceptors بنطاق Scoped لأنها تعتمد على المستخدم الحالي للطلب
        services.AddScoped<AuditableEntityInterceptor>();
        services.AddScoped<AuditTrailInterceptor>();
        services.AddScoped<InsertOutboxMessagesInterceptor>();
        services.AddScoped<SessionContextInterceptor>();

        // التفويض بالصلاحيات
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();

        // معالجة الأخطاء الموحدة بصيغة ProblemDetails
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddProblemDetails(options => options.CustomizeProblemDetails = ctx =>
        {
            // معرّف التتبع في كل رد خطأ لربطه بسجلات الخادم عند الدعم الفني
            ctx.ProblemDetails.Extensions["traceId"] = ctx.HttpContext.TraceIdentifier;
            ctx.ProblemDetails.Instance = $"{ctx.HttpContext.Request.Method} {ctx.HttpContext.Request.Path}";
        });

        return services;
    }
}
