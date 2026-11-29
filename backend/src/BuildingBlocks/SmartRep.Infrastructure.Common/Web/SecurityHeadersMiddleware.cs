using Microsoft.AspNetCore.Http;

namespace SmartRep.Infrastructure.Common.Web;

/// <summary>
/// يضيف رؤوس الأمان القياسية لكل رد (توصيات OWASP Secure Headers):
/// منع تخمين نوع المحتوى، منع تضمين الصفحات في إطارات (Clickjacking)،
/// تقليل المعلومات المرسلة للمواقع الأخرى، وسياسة محتوى صارمة لأن الـ API لا يقدم صفحات.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Permissions-Policy"] = "geolocation=(), camera=(), microphone=()";
            headers["Cross-Origin-Opener-Policy"] = "same-origin";

            // صفحات التوثيق (Scalar) ولوحة Hangfire تحتاج سكربتات، فنستثنيها من السياسة الصارمة
            var path = context.Request.Path;
            if (!path.StartsWithSegments("/scalar") && !path.StartsWithSegments("/hangfire"))
            {
                headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
            }

            // إخفاء نوع الخادم حتى لا نسهّل على المهاجم معرفة التقنية وإصدارها
            headers.Remove("Server");
            headers.Remove("X-Powered-By");
            return Task.CompletedTask;
        });

        return next(context);
    }
}
