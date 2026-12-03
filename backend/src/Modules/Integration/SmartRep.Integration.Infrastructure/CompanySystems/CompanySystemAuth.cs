using System.Net.Http.Headers;
using System.Text.RegularExpressions;

namespace SmartRep.Integration.Infrastructure.CompanySystems;

/// <summary>
/// طرق المصادقة بالمفتاح مع أنظمة الشركة عبر HTTP (F0.7)، تُختار لكل نظام بالإعداد <c>Auth</c>. هما ما يقبله العقد المنشور.
/// طريقة تحتاج رمزاً يتجدد (OAuth مثلاً) تُضاف في محوّلها: معالجاً في سلسلة عميله يضع الرمز في كل محاولة.
/// </summary>
public static partial class CompanySystemAuth
{
    /// <summary>المفتاح في رأس خاص (<see cref="CompanySystemEndpoint.ApiKeyHeader"/>).</summary>
    public const string ApiKey = "ApiKey";

    /// <summary>المفتاح في <c>Authorization: Bearer</c>.</summary>
    public const string Bearer = "Bearer";

    public const string DefaultApiKeyHeader = "X-Api-Key";

    /// <summary>يضع المفتاح في رؤوس عميل النظام بالطريقة المضبوطة. بلا مفتاح لا يضع شيئاً.</summary>
    public static void Apply(HttpClient client, CompanySystemEndpoint endpoint)
    {
        if (string.IsNullOrEmpty(endpoint.ApiKey))
        {
            return;
        }

        if (string.Equals(endpoint.Auth, Bearer, StringComparison.OrdinalIgnoreCase))
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", endpoint.ApiKey);
        }
        else
        {
            client.DefaultRequestHeaders.Add(endpoint.ApiKeyHeader, endpoint.ApiKey);
        }
    }

    /// <summary>اسم رأس HTTP صالح (RFC 9110 token)، وليس <c>Authorization</c> التي لها طريقة <see cref="Bearer"/>.</summary>
    public static bool IsValidHeaderName(string? name) =>
        !string.IsNullOrEmpty(name) && HeaderToken().IsMatch(name) && !string.Equals(name, "Authorization", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"^[!#$%&'*+\-.^_`|~0-9A-Za-z]+$")]
    private static partial Regex HeaderToken();
}
