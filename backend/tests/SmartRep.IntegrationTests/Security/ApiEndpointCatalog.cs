using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests.Security;

/// <summary>نوع حماية نقطة API كما يقرؤه الخادم نفسه من بيانات النقطة.</summary>
public enum EndpointProtection
{
    /// <summary>محمية بصلاحية (أو أكثر): الطبيعي لكل نقطة عمل.</summary>
    Permission,

    /// <summary>عامة بلا دخول (الدخول، التجديد، الفحص).</summary>
    Public,

    /// <summary>للأنظمة الخارجية بمفتاح API ونطاقاته، لا لجلسات المستخدمين.</summary>
    ApiKey,

    /// <summary>تكفيها الجلسة دون صلاحية: كل مستخدم مسجّل يصل إليها (شؤونه الذاتية فقط).</summary>
    AuthenticatedOnly,
}

/// <summary>
/// نقطة API بصلاحياتها. <see cref="PermissionGroups"/>: كل مجموعة يجب تحققها (و)، ويكفي من المجموعة صلاحية واحدة (أو)،
/// كما يطبّقها الخادم: صلاحية مجموعة المسارات وصلاحية النقطة معاً.
/// </summary>
public sealed record ApiEndpoint(
    string Method, string Route, EndpointProtection Protection, IReadOnlyList<IReadOnlyList<string>> PermissionGroups, RoutePattern Pattern,
    IReadOnlyList<string> AcceptsContentTypes)
{
    /// <summary>معاملات المسار عدا رقم الإصدار (<c>v{version}</c>) الذي يُملأ دائماً بـ 1.</summary>
    public bool HasRouteParameters => Pattern.Parameters.Any(p => p.Name != VersionParameter);

    public const string VersionParameter = "version";

    public string Key => $"{Method} {Route}";

    /// <summary>نقطة لا تقبل إلا ملفات (multipart): التوجيه يرفض غيرها بـ 415 قبل التفويض.</summary>
    public bool AcceptsMultipart => AcceptsContentTypes.Any(t => t.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase));

    /// <summary>هل تكفي صلاحيات المستخدم للوصول؟</summary>
    public bool AllowsPermissions(IReadOnlyCollection<string> userPermissions) =>
        PermissionGroups.All(group => group.Any(userPermissions.Contains));

    /// <summary>المسار بقيم صالحة لقيود المعاملات ({id:guid} معرّف، {n:int} رقم...)، فيصل الطلب إلى التفويض لا إلى 404.</summary>
    public string SampleUrl()
    {
        var segments = Pattern.PathSegments.Select(segment => string.Concat(segment.Parts.Select(part => part switch
        {
            RoutePatternLiteralPart literal => literal.Content,
            RoutePatternParameterPart parameter => SampleValue(parameter),
            RoutePatternSeparatorPart separator => separator.Content,
            _ => string.Empty,
        })));
        return "/" + string.Join('/', segments);
    }

    private static string SampleValue(RoutePatternParameterPart parameter)
    {
        if (parameter.Name == VersionParameter)
        {
            return "1";
        }

        var constraints = parameter.ParameterPolicies.Select(p => p.Content ?? string.Empty).ToList();
        if (constraints.Contains("guid"))
        {
            return Guid.NewGuid().ToString();
        }

        if (constraints.Any(c => c is "int" or "long" or "decimal" or "double"))
        {
            return "1";
        }

        if (constraints.Contains("datetime"))
        {
            return "2026-01-01";
        }

        return constraints.Contains("bool") ? "true" : "x";
    }
}

/// <summary>كل نقاط الـ API في التطبيق العامل، مقروءة من بيانات التوجيه والتفويض الفعلية لا من قائمة يدوية.</summary>
public static class ApiEndpointCatalog
{
    public static IReadOnlyList<ApiEndpoint> Read(SmartRepApiFactory factory)
    {
        _ = factory.Server;
        var source = factory.Services.GetRequiredService<EndpointDataSource>();
        var result = new List<ApiEndpoint>();

        foreach (var endpoint in source.Endpoints.OfType<RouteEndpoint>())
        {
            // المسار كما يكتبه المستخدم: الإصدار v1 بدل معامل الإصدار، وبلا شرطة مائلة زائدة في آخره
            var route = "/" + (endpoint.RoutePattern.RawText ?? string.Empty).TrimStart('/').Replace("v{version:apiVersion}", "v1", StringComparison.Ordinal).TrimEnd('/');
            if (!route.StartsWith("/api/", StringComparison.Ordinal))
            {
                continue;
            }

            var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["GET"];
            var groups = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()
                .Select(a => a.Policy)
                .Where(p => p is not null && p.StartsWith(PermissionPolicyProvider.Prefix, StringComparison.Ordinal))
                .Select(p => (IReadOnlyList<string>)p![PermissionPolicyProvider.Prefix.Length..].Split(PermissionPolicyProvider.AnySeparator))
                .ToList();

            var protection =
                endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null ? EndpointProtection.Public
                : groups.Count > 0 ? EndpointProtection.Permission
                : UsesApiKey(endpoint) ? EndpointProtection.ApiKey
                : EndpointProtection.AuthenticatedOnly;

            foreach (var method in methods)
            {
                var accepts = endpoint.Metadata.GetMetadata<IAcceptsMetadata>()?.ContentTypes ?? [];
                result.Add(new ApiEndpoint(method, route, protection, groups, endpoint.RoutePattern, accepts));
            }
        }

        return result.OrderBy(e => e.Route, StringComparer.Ordinal).ThenBy(e => e.Method, StringComparer.Ordinal).ToList();
    }

    private static bool UsesApiKey(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>().Any(p => p.AuthenticationSchemes.Contains("ApiKey", StringComparer.Ordinal))
        || endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.AuthenticationSchemes?.Contains("ApiKey", StringComparison.Ordinal) == true);
}
