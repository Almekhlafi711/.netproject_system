using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Identity.Application.Auth;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Presentation;

public sealed record LoginRequest(string UserName, string Password, string DeviceId, string? DeviceName, string Platform);

public sealed record DemoLoginRequest(string UserName, string DeviceId, string? DeviceName);

/// <summary>في الويب يُترك RefreshToken فارغاً ويُقرأ من الـ Cookie تلقائياً.</summary>
public sealed record RefreshRequest(string? RefreshToken, string DeviceId);

public sealed record LogoutRequest(string? RefreshToken);

/// <summary>
/// رد الدخول. في الويب يكون RefreshToken فارغاً لأنه أُرسل في Cookie لا تستطيع JavaScript قراءتها
/// (حماية من سرقته عبر ثغرات XSS). في الهاتف يُعاد في الجسم ليُحفظ في التخزين الآمن للجهاز.
/// </summary>
public sealed record AuthResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string? RefreshToken,
    DateTime RefreshTokenExpiresAtUtc,
    UserProfile User);

/// <summary>
/// نقاط المصادقة تحت <c>/api/v1/auth</c>. ما يقبل بيانات اعتماد (الدخول، والدخول السريع، وتغيير كلمة المرور) محمي بحد صارم
/// ضد التخمين؛ أما التجديد فله حد مستقل أرحب: مكتب فرع كامل خلف عنوان IP واحد يجدد جلساته معاً (كل 15 دقيقة، وبعد
/// تغيير صلاحيات دور كامل) دون أن يُحسب ذلك تخميناً فيُطرد المستخدمون.
/// </summary>
public static class AuthEndpoints
{
    /// <summary>اسم سياسة تحديد المعدل لمسارات بيانات الاعتماد (تُعرَّف في الـ Host).</summary>
    public const string RateLimitPolicy = "auth";

    /// <summary>سياسة تجديد الجلسة: لا تُخمَّن (التوكن عشوائي 64 بايت)، فحدها للحماية من الإغراق فقط.</summary>
    public const string RefreshRateLimitPolicy = "auth-refresh";

    private const string RefreshCookieName = "smartrep_rt";
    private const string RefreshCookiePath = "/api/v1/auth";

    public static void Map(IEndpointRouteBuilder api)
    {
        var auth = api.MapGroup("auth").WithTags("Auth");

        auth.MapPost("login", async (LoginRequest request, HttpContext http, ICommandHandler<LoginCommand, AuthResult> handler, CancellationToken ct) =>
            {
                var command = new LoginCommand(
                    request.UserName, request.Password, request.DeviceId, request.DeviceName, request.Platform,
                    http.Connection.RemoteIpAddress?.ToString());
                return ToResponse(await handler.Handle(command, ct), request.Platform == "web", http);
            })
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicy)
            .WithName("Login")
            .Produces<AuthResponse>()
            .WithSummary("تسجيل الدخول وإصدار التوكنات");

        auth.MapPost("refresh", async (RefreshRequest request, HttpContext http, ICommandHandler<RefreshSessionCommand, AuthResult> handler, CancellationToken ct) =>
            {
                var fromCookie = string.IsNullOrEmpty(request.RefreshToken);
                var token = fromCookie ? http.Request.Cookies[RefreshCookieName] : request.RefreshToken;
                if (string.IsNullOrEmpty(token))
                {
                    return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "انتهت الجلسة",
                        detail: "لا يوجد توكن تجديد. يرجى تسجيل الدخول.");
                }

                var command = new RefreshSessionCommand(token, request.DeviceId, http.Connection.RemoteIpAddress?.ToString());
                return ToResponse(await handler.Handle(command, ct), fromCookie, http);
            })
            .AllowAnonymous()
            .RequireRateLimiting(RefreshRateLimitPolicy)
            .WithName("RefreshSession")
            .Produces<AuthResponse>()
            .WithSummary("تجديد الجلسة (مع تدوير توكن التجديد)");

        auth.MapPost("logout", async (LogoutRequest request, HttpContext http, ICommandHandler<LogoutCommand> handler, CancellationToken ct) =>
            {
                var token = request.RefreshToken ?? http.Request.Cookies[RefreshCookieName];
                if (!string.IsNullOrEmpty(token))
                {
                    await handler.Handle(new LogoutCommand(token), ct);
                }

                http.Response.Cookies.Delete(RefreshCookieName, new CookieOptions { Path = RefreshCookiePath });
                return Results.NoContent();
            })
            .AllowAnonymous()
            .RequireRateLimiting(RefreshRateLimitPolicy)
            .WithName("Logout")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("تسجيل الخروج وإبطال الجلسة");

        // الدخول السريع لحسابات العرض: لا يُسجَّل المسار أصلاً خارج بيئة التطوير أو دون تفعيله صراحةً
        var config = api.ServiceProvider.GetRequiredService<IConfiguration>();
        var environment = api.ServiceProvider.GetRequiredService<IHostEnvironment>();
        if (environment.IsDevelopment() && config.GetValue<bool>("Demo:QuickLogin"))
        {
            auth.MapGet("demo-accounts", async (IQueryHandler<GetDemoAccountsQuery, IReadOnlyList<DemoAccount>> handler, CancellationToken ct) =>
                    (await handler.Handle(new GetDemoAccountsQuery(), ct)).ToOk())
                .AllowAnonymous()
                .RequireRateLimiting(RefreshRateLimitPolicy)
                .WithSummary("حسابات العرض للدخول السريع (التطوير فقط)");

            auth.MapPost("demo-login", async (DemoLoginRequest request, HttpContext http, ICommandHandler<DemoLoginCommand, AuthResult> handler, CancellationToken ct) =>
                    ToResponse(await handler.Handle(new DemoLoginCommand(request.UserName, request.DeviceId, request.DeviceName, http.Connection.RemoteIpAddress?.ToString()), ct), true, http))
                .AllowAnonymous()
                .RequireRateLimiting(RateLimitPolicy)
                .Produces<AuthResponse>()
                .WithSummary("دخول سريع بحساب عرض دون كلمة مرور (التطوير فقط)");
        }

        auth.MapGet("me", async (IQueryHandler<GetCurrentUserQuery, UserProfile> handler, CancellationToken ct) =>
                (await handler.Handle(new GetCurrentUserQuery(), ct)).ToOk())
            .RequireAuthorization()
            .WithName("GetCurrentUser")
            .WithSummary("بيانات المستخدم الحالي وصلاحياته ونطاقه");

        auth.MapPost("change-password", async (ChangePasswordCommand command, ICommandHandler<ChangePasswordCommand> handler, CancellationToken ct) =>
                (await handler.Handle(command, ct)).ToNoContent())
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy)
            .WithName("ChangePassword")
            .WithSummary("تغيير كلمة المرور");
    }

    private static IResult ToResponse(Result<AuthResult> result, bool useCookie, HttpContext http)
    {
        if (result.IsFailure)
        {
            return result.ToProblem();
        }

        var auth = result.Value;
        if (!useCookie)
        {
            return Results.Ok(new AuthResponse(auth.AccessToken, auth.AccessTokenExpiresAtUtc, auth.RefreshToken, auth.RefreshTokenExpiresAtUtc, auth.User));
        }

        // Cookie محمية: HttpOnly (لا تقرؤها JavaScript)، Secure (HTTPS فقط)، SameSite=Strict (لا تُرسل من مواقع أخرى
        // فتمنع هجمات CSRF)، ومسارها مقصور على مسارات المصادقة فلا تُرسل مع بقية الطلبات
        http.Response.Cookies.Append(RefreshCookieName, auth.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = RefreshCookiePath,
            Expires = auth.RefreshTokenExpiresAtUtc,
            IsEssential = true,
        });

        return Results.Ok(new AuthResponse(auth.AccessToken, auth.AccessTokenExpiresAtUtc, null, auth.RefreshTokenExpiresAtUtc, auth.User));
    }
}
