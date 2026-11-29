using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using SmartRep.Identity.Presentation;

namespace SmartRep.Api.Extensions;

/// <summary>إعدادات الأمان على مستوى الخادم كله.</summary>
internal static class SecurityExtensions
{
    public const string CorsPolicy = "frontends";

    public static IServiceCollection AddApiSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        // آمن افتراضياً (Secure by default): أي Endpoint لم يُحدَّد له تفويض صراحةً يتطلب مستخدماً مسجلاً.
        // النقاط العامة (الدخول، الصحة) يجب أن تُعلَّم AllowAnonymous صراحةً، فلا تُكشف نقطة بالخطأ.
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        // CORS: فقط عناوين واجهاتنا المعروفة يُسمح لها باستدعاء الـ API من المتصفح
        var origins = configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];
        services.AddCors(options => options.AddPolicy(CorsPolicy, policy => policy
            .WithOrigins(origins)
            .WithMethods("GET", "POST", "PUT", "DELETE")
            .WithHeaders("Authorization", "Content-Type", "Idempotency-Key", "X-Device-Id", "Accept-Language")
            .WithExposedHeaders("Location", "Idempotent-Replayed")

            // مطلوب لإرسال Cookie توكن التجديد من تطبيق الويب
            .AllowCredentials()
            .SetPreflightMaxAge(TimeSpan.FromMinutes(10))));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // مسارات الدخول: 10 محاولات في الدقيقة لكل عنوان IP (حماية من التخمين الآلي لكلمات المرور).
            // القيمة قابلة للضبط من الإعدادات (اختبارات التكامل ترفعها لأنها تسجل الدخول مرات كثيرة)
            var authPermitLimit = configuration.GetValue("RateLimiting:AuthPermitLimit", 10);
            options.AddPolicy(AuthEndpoints.RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = authPermitLimit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

            // تجديد الجلسات: مستخدمو مكتب كامل قد يشتركون في IP واحد ويجددون معاً (بعد تغيير صلاحيات دورهم مثلاً)
            var refreshPermitLimit = configuration.GetValue("RateLimiting:RefreshPermitLimit", 120);
            options.AddPolicy(AuthEndpoints.RefreshRateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = refreshPermitLimit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

            // حد عام لكل مستخدم (أو IP إن لم يكن مسجلاً) يحمي الخادم من الإغراق (OWASP API4)
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                RateLimitPartition.GetTokenBucketLimiter(
                    context.User.FindFirst("sub")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = 300,
                        TokensPerPeriod = 100,
                        ReplenishmentPeriod = TimeSpan.FromSeconds(10),
                        QueueLimit = 0,
                    }));

            options.OnRejected = async (context, ct) =>
            {
                await Results.Problem(
                        statusCode: StatusCodes.Status429TooManyRequests,
                        title: "طلبات كثيرة",
                        detail: "تجاوزت الحد المسموح من الطلبات. انتظر قليلاً ثم حاول مجدداً.")
                    .ExecuteAsync(context.HttpContext);
            };
        });

        // HSTS: يُلزم المتصفح باستخدام HTTPS فقط مع نطاقنا لمدة سنة
        services.AddHsts(options =>
        {
            options.MaxAge = TimeSpan.FromDays(365);
            options.IncludeSubDomains = true;
        });

        return services;
    }
}
