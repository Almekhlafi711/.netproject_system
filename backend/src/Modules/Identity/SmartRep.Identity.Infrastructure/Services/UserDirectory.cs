using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Access;
using SmartRep.Identity.Infrastructure.Persistence;

namespace SmartRep.Identity.Infrastructure.Services;

/// <summary>
/// تنفيذ دليل المستخدمين داخل وحدة الهوية (المالكة لبيانات المستخدمين). الصلاحيات فيه هي الفعلية نفسها التي يحملها
/// التوكن (الأساسية + الإضافية السارية)، فمن مُنح صلاحية يُعامل بها فوراً في كل الوحدات (توجيه الاعتمادات والإنذارات...).
/// </summary>
internal sealed class UserDirectory(SmartRepIdentityDbContext db, EffectivePermissions effectivePermissions) : IUserDirectory
{
    public Task<IReadOnlyList<DirectoryUser>> GetCompanyUsersAsync(Guid companyId, CancellationToken cancellationToken) =>
        LoadAsync(db.Users.AsNoTracking().Where(u => u.CompanyId == companyId && u.IsActive), cancellationToken);

    public Task<IReadOnlyList<DirectoryUser>> GetUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        LoadAsync(db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)), cancellationToken);

    public async Task<IReadOnlyList<DirectoryUser>> GetTeamMembersAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken) =>
        teamIds.Count == 0
            ? []
            : await LoadAsync(db.Users.AsNoTracking().Where(u => u.IsActive && u.TeamId != null && teamIds.Contains(u.TeamId.Value)), cancellationToken);

    /// <summary>استعلامان مهما كثر المستخدمون: المستخدمون بصلاحيات أدوارهم، ثم صلاحياتهم الإضافية السارية معاً.</summary>
    private async Task<IReadOnlyList<DirectoryUser>> LoadAsync(IQueryable<Domain.Users.AppUser> users, CancellationToken cancellationToken)
    {
        var rows = await Project(users).ToListAsync(cancellationToken);
        var grants = await effectivePermissions.ActiveGrantsAsync([.. rows.Select(u => u.Id)], cancellationToken);
        return
        [
            .. rows.Select(u => grants.TryGetValue(u.Id, out var additional)
                ? u with { Permissions = [.. u.Permissions.Union(additional.Select(g => g.Permission), StringComparer.Ordinal)] }
                : u),
        ];
    }

    private static IQueryable<DirectoryUser> Project(IQueryable<Domain.Users.AppUser> users) =>
        users
            .OrderBy(u => u.FullName)
            .Select(u => new DirectoryUser(
                u.Id,
                u.FullName,
                u.UserRoles.Select(ur => ur.Role.Name!).ToList(),
                u.BranchId,
                u.TeamId,
                u.IsActive,
                (ScopeLevel)u.ScopeLevel,

                // صلاحيات الوظيفة الأساسية، وتُضاف إليها الإضافية السارية في LoadAsync
                u.UserRoles.SelectMany(ur => ur.Role.Claims)
                    .Where(c => c.ClaimType == SmartRepClaimTypes.Permission)
                    .Select(c => c.ClaimValue!)
                    .Distinct()
                    .ToList()));
}
