using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using SmartRep.Application.Abstractions.Security;

namespace SmartRep.Infrastructure.Common.Security;

/// <summary>
/// يقرأ المستخدم الحالي ونطاقه وصلاحياته من الـ Claims داخل توكن JWT الموقَّع.
/// التوكن موقَّع من الخادم، فلا يستطيع العميل تعديل نطاقه أو صلاحياته دون أن يُكشف.
/// </summary>
public sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private DataScope? _scope;
    private HashSet<string>? _permissions;

    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid UserId =>
        Guid.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier) ?? Principal?.FindFirstValue("sub"), out var id)
            ? id
            : throw new InvalidOperationException("لا يوجد مستخدم مصادق في الطلب الحالي.");

    public string? UserName => Principal?.FindFirstValue(ClaimTypes.Name) ?? Principal?.FindFirstValue("name");

    public string? FullName => Principal?.FindFirstValue(SmartRepClaimTypes.FullName) ?? UserName;

    // توكناتنا تستخدم الاسم القصير "role" (MapInboundClaims معطّل)، ونقبل الاسم الطويل احتياطاً
    public IReadOnlyCollection<string> Roles =>
        Principal?.FindAll(c => c.Type is "role" or ClaimTypes.Role).Select(c => c.Value).ToList() ?? [];

    public DataScope Scope => _scope ??= ReadScope();

    public string? DeviceId => Principal?.FindFirstValue(SmartRepClaimTypes.DeviceId);

    public bool HasPermission(string permission)
    {
        _permissions ??= Principal?.FindAll(SmartRepClaimTypes.Permission).Select(c => c.Value).ToHashSet(StringComparer.Ordinal)
                         ?? [];
        return _permissions.Contains(permission);
    }

    private DataScope ReadScope()
    {
        if (!IsAuthenticated)
        {
            return DataScope.Empty;
        }

        var level = Enum.TryParse<ScopeLevel>(Principal!.FindFirstValue(SmartRepClaimTypes.ScopeLevel), out var l)
            ? l
            : ScopeLevel.None;

        return new DataScope(
            level,
            ReadGuid(SmartRepClaimTypes.CompanyId),
            ReadGuid(SmartRepClaimTypes.BranchId),
            ReadGuid(SmartRepClaimTypes.TeamId),
            ReadGuid(SmartRepClaimTypes.WarehouseId),

            // عميل خارجي مصادق بمفتاحه (لا مستخدم): نطاقه شركته فقط وبلا هوية مستخدم
            ReadGuid(ClaimTypes.NameIdentifier) ?? ReadGuid("sub"));
    }

    private Guid? ReadGuid(string claimType) =>
        Guid.TryParse(Principal?.FindFirstValue(claimType), out var value) ? value : null;
}
