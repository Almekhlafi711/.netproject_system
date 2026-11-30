using Microsoft.AspNetCore.Http;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Domain;

namespace SmartRep.Identity.Infrastructure.Authentication;

/// <summary>
/// D4 (الوحدة 2): كلمة المرور المؤقتة تُفرض في الخادم لا في الواجهة. من أُنشئ حسابه أو أُعيدت كلمة مروره يحمل توكنه
/// علامة <see cref="SmartRepClaimTypes.PasswordChangeRequired"/>، فلا يصل إلا إلى تغييرها وبياناته والخروج وتجديد الجلسة؛
/// وكل طلب آخر يُرد بـ 403 برمز واضح. بعد التغيير تتغير بصمة الأمان فيُرفض التوكن القديم ويصدر جديد بلا العلامة.
/// </summary>
public sealed class PasswordChangeGateMiddleware(RequestDelegate next)
{
    private static readonly PathString[] Allowed =
    [
        "/api/v1/auth/change-password",
        "/api/v1/auth/me",
        "/api/v1/auth/logout",
        "/api/v1/auth/refresh",
    ];

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated == true
            && context.User.HasClaim(SmartRepClaimTypes.PasswordChangeRequired, "true")
            && !Allowed.Any(path => context.Request.Path.StartsWithSegments(path, StringComparison.OrdinalIgnoreCase)))
        {
            var error = IdentityErrors.PasswordChangeRequired;
            await Results.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "غيّر كلمة المرور المؤقتة",
                    detail: error.Message,
                    extensions: new Dictionary<string, object?> { ["code"] = error.Code })
                .ExecuteAsync(context);
            return;
        }

        await next(context);
    }
}
