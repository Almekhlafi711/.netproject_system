using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Users;

public sealed record RoleOption(string Name, string ArabicName, string DefaultScope, bool IsCommercial, IReadOnlyList<string> Permissions);

public sealed record UnitOption(Guid Id, Guid? BranchId, string Code, string Name, string? Detail);

/// <summary>كل ما تحتاجه شاشة المستخدمين لبناء قوائم الاختيار: الأدوار بصلاحياتها ونطاقها الافتراضي، والفروع والفرق والمستودعات.</summary>
public sealed record AccessOptions(
    IReadOnlyList<RoleOption> Roles, IReadOnlyList<UnitOption> Branches, IReadOnlyList<UnitOption> Teams, IReadOnlyList<UnitOption> Warehouses,
    IReadOnlyList<string[]> ConflictingPairs);

public sealed record GetAccessOptionsQuery : IQuery<AccessOptions>;

internal sealed class GetAccessOptionsHandler(
    IIdentityDbContext db, ICurrentUser user, IOrganizationDirectory organization, IInventoryDirectory inventory)
    : IQueryHandler<GetAccessOptionsQuery, AccessOptions>
{
    public async Task<Result<AccessOptions>> Handle(GetAccessOptionsQuery query, CancellationToken cancellationToken)
    {
        var companyId = user.Scope.CompanyId!.Value;
        var roles = await db.Roles.AsNoTracking()
            .OrderBy(r => r.Name)
            .Select(r => new { r.Name, r.ArabicName, Permissions = r.Claims.Where(c => c.ClaimType == SmartRepClaimTypes.Permission).Select(c => c.ClaimValue!).ToList() })
            .ToListAsync(cancellationToken);
        var branches = await organization.GetCompanyBranchesAsync(companyId, cancellationToken);
        var teams = await organization.GetCompanyTeamsAsync(companyId, cancellationToken);
        var warehouses = await inventory.GetWarehousesAsync(companyId, cancellationToken);

        return new AccessOptions(
            roles.Select(r => new RoleOption(
                r.Name!, r.ArabicName, (Roles.DefaultScope.TryGetValue(r.Name!, out var scope) ? scope : ScopeLevel.Own).ToString(),
                !Roles.NonCommercial.Contains(r.Name!), r.Permissions)).ToList(),
            branches.Select(b => new UnitOption(b.Id, null, b.Code, b.Name, null)).ToList(),
            teams.Select(t => new UnitOption(t.Id, t.BranchId, t.Code, t.Name, t.TerritoryName)).ToList(),
            warehouses.Select(w => new UnitOption(w.Id, w.BranchId, w.Code, w.Name, null)).ToList(),
            Permissions.ConflictingPairs.Select(p => new[] { p.First, p.Second }).ToList());
    }
}
