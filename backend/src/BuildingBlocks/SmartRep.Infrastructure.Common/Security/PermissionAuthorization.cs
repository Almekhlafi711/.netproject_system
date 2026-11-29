using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Options;
using SmartRep.Application.Abstractions.Security;

namespace SmartRep.Infrastructure.Common.Security;

/// <summary>متطلب تفويض: يجب أن يملك المستخدم إحدى الصلاحيات المحددة (غالباً صلاحية واحدة).</summary>
public sealed class PermissionRequirement(IReadOnlyList<string> permissions) : IAuthorizationRequirement
{
    public IReadOnlyList<string> Permissions { get; } = permissions;
}

/// <summary>يتحقق من وجود الصلاحية ضمن Claims المستخدم (المصدرة في التوكن الموقَّع).</summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (requirement.Permissions.Any(p => context.User.HasClaim(SmartRepClaimTypes.Permission, p)))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// ينشئ سياسة التفويض عند الطلب من اسمها (<c>perm:sales.invoices.create</c>)،
/// فلا نحتاج لتعريف عشرات السياسات يدوياً عند بدء التشغيل.
/// </summary>
public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    : DefaultAuthorizationPolicyProvider(options)
{
    public const string Prefix = "perm:";

    /// <summary>فاصل «أيٌّ من» في اسم السياسة: <c>perm:a|b</c>.</summary>
    public const char AnySeparator = '|';

    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (!policyName.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return await base.GetPolicyAsync(policyName);
        }

        return new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new PermissionRequirement(policyName[Prefix.Length..].Split(AnySeparator)))
            .Build();
    }
}

public static class PermissionEndpointExtensions
{
    /// <summary>
    /// يحمي Endpoint بصلاحية: <c>.RequirePermission(Permissions.Organization.Manage)</c>.
    /// المستخدم بلا الصلاحية يحصل على 403، وغير المسجل يحصل على 401.
    /// </summary>
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(PermissionPolicyProvider.Prefix + permission);

    /// <summary>
    /// يكفي امتلاك إحدى الصلاحيات: مثل سجل الرحلات يراه المندوب لرحلاته والمشرف لفريقه
    /// (ونطاق البيانات يحدد ما يراه كل منهما).
    /// </summary>
    public static TBuilder RequireAnyPermission<TBuilder>(this TBuilder builder, params string[] permissions)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(PermissionPolicyProvider.Prefix + string.Join(PermissionPolicyProvider.AnySeparator, permissions));
}
