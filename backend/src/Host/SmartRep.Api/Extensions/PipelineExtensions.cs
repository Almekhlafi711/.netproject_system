using Asp.Versioning;
using Hangfire;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Scalar.AspNetCore;
using Serilog;
using Serilog.Events;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Web;

namespace SmartRep.Api.Extensions;

/// <summary>خط معالجة الطلبات وتعريف المسارات.</summary>
internal static class PipelineExtensions
{
    public static WebApplication UseApiPipeline(this WebApplication app)
    {
        // 1) تحويل أي استثناء غير معالج إلى ProblemDetails (يجب أن يكون أولاً ليلتقط أخطاء كل ما بعده)
        app.UseExceptionHandler();

        // 2) سطر سجل واحد لكل طلب: المسار، الحالة، المدة
        // العميل الذي أغلق الاتصال قبل الرد (إغلاق الصفحة، انقطاع الشبكة) ليس خطأ خادم، فلا يُسجَّل Error
        app.UseSerilogRequestLogging(options => options.GetLevel = (context, _, exception) =>
            context.RequestAborted.IsCancellationRequested ? LogEventLevel.Information
            : exception is not null || context.Response.StatusCode >= StatusCodes.Status500InternalServerError ? LogEventLevel.Error
            : LogEventLevel.Information);

        // 3) رؤوس الأمان على كل رد
        app.UseMiddleware<SecurityHeadersMiddleware>();

        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseHttpsRedirection();
        app.UseCors(SecurityExtensions.CorsPolicy);

        // 4) المصادقة قبل التفويض، والتفويض قبل حد المعدل (ليُحسب الحد لكل مستخدم مسجل)
        app.UseAuthentication();

        // كلمة المرور المؤقتة تُفرض في الخادم: قبل تغييرها لا يصل المستخدم إلا إلى تغييرها (الوحدة 2، D4)
        app.UseMiddleware<SmartRep.Identity.Infrastructure.Authentication.PasswordChangeGateMiddleware>();
        app.UseAuthorization();
        app.UseRateLimiter();
        return app;
    }

    public static WebApplication MapApiEndpoints(this WebApplication app, IEnumerable<IModule> modules)
    {
        // كل الوحدات تحت /api/v1 ، وكل وحدة تضيف بادئتها (org, gov, auth, identity ...)
        var api = app.NewVersionedApi()
            .MapGroup("api/v{version:apiVersion}")
            .HasApiVersion(new ApiVersion(1, 0));

        foreach (var module in modules)
        {
            module.MapEndpoints(api);
            module.MapHubs(app);
        }

        return app;
    }

    public static WebApplication MapOperationalEndpoints(this WebApplication app, IEnumerable<IModule> modules)
    {
        // فحص الصحة: بدون تفاصيل داخلية في الرد (لا نكشف أسماء الخوادم أو أخطاء الاتصال)
        app.MapHealthChecks("/health", new HealthCheckOptions()).AllowAnonymous();

        if (app.Environment.IsDevelopment())
        {
            // صفحة التوثيق التفاعلية: في بيئة التطوير فقط
            app.MapOpenApi().WithDocumentPerVersion().AllowAnonymous();
            app.MapScalarApiReference(options => options
                .WithTitle("SmartRep API")
                .AddPreferredSecuritySchemes("Bearer"))
                .AllowAnonymous();

            // لوحة Hangfire: افتراضياً لا تُفتح إلا من نفس الجهاز (localhost)
            app.MapHangfireDashboard("/hangfire").AllowAnonymous();
        }

        // تسجيل المهام المجدولة لكل وحدة
        var jobs = app.Services.GetRequiredService<IRecurringJobManager>();
        foreach (var module in modules)
        {
            module.ConfigureJobs(jobs);
        }

        return app;
    }
}
