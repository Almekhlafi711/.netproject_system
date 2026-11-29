using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Integration.Application.Clients;
using SmartRep.Integration.Infrastructure.Persistence;
using SmartRep.Integration.Presentation;

namespace SmartRep.Integration.Infrastructure.Security;

/// <summary>
/// مصادقة العملاء الخارجيين بالمفتاح (<c>X-Api-Key</c>): بحث بالمقدمة، مقارنة البصمة بزمن ثابت، ثم التحقق من أن العميل
/// فعّال وغير منتهٍ. لا يُعرف من الرفض أي الشروط فشل. الاستخدام يُسجَّل بتحديث مباشر لا يمر بسجل التدقيق.
/// </summary>
internal sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, IntegrationDbContext db, TimeProvider time)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(ExternalApi.Header, out var values) || string.IsNullOrWhiteSpace(values))
        {
            return AuthenticateResult.NoResult();
        }

        var key = values.ToString().Trim();
        var prefix = ApiKeys.PrefixOf(key);
        if (prefix is null)
        {
            return AuthenticateResult.Fail("صيغة المفتاح غير صحيحة.");
        }

        var client = await db.ApiClients.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(c => c.KeyPrefix == prefix && !c.IsDeleted, Context.RequestAborted);
        var now = time.GetUtcNow().UtcDateTime;
        if (client is null || !ApiKeys.Matches(key, client.SecretHash) || !client.IsUsable(now))
        {
            return AuthenticateResult.Fail("المفتاح غير صالح أو ملغى أو منتهي الصلاحية.");
        }

        var ip = Context.Connection.RemoteIpAddress?.ToString();
        await db.ApiClients.Where(c => c.Id == client.Id).ExecuteUpdateAsync(
            s => s.SetProperty(c => c.LastUsedAtUtc, now).SetProperty(c => c.LastUsedIp, ip).SetProperty(c => c.UsageCount, c => c.UsageCount + 1),
            Context.RequestAborted);

        List<Claim> claims =
        [
            new(ExternalApi.ClientIdClaim, client.Id.ToString()),
            new(ExternalApi.ClientNameClaim, client.Name),

            // اسم المنفّذ في سجل التدقيق لأي تغيير يجريه العميل
            new("name", $"عميل API: {client.Name}"),
            new(SmartRepClaimTypes.CompanyId, client.CompanyId.ToString()),
            .. client.ScopeList.Select(s => new Claim(ExternalApi.ScopeClaim, s)),
        ];
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name)), Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = $"{ExternalApi.Scheme} header=\"{ExternalApi.Header}\"";
        return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized, title: "مفتاح غير صالح",
                detail: "أرسل مفتاح العميل الفعّال في الترويسة X-Api-Key.")
            .ExecuteAsync(Context);
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        Results.Problem(
                statusCode: StatusCodes.Status403Forbidden, title: "نطاق غير ممنوح",
                detail: "مفتاح هذا العميل لا يملك النطاق المطلوب لهذه العملية.")
            .ExecuteAsync(Context);
}
