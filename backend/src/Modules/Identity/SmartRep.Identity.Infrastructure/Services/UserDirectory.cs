using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Infrastructure.Persistence;

namespace SmartRep.Identity.Infrastructure.Services;

/// <summary>تنفيذ دليل المستخدمين داخل وحدة الهوية (المالكة لبيانات المستخدمين).</summary>
internal sealed class UserDirectory(SmartRepIdentityDbContext db) : IUserDirectory
{
    public async Task<IReadOnlyList<DirectoryUser>> GetCompanyUsersAsync(Guid companyId, CancellationToken cancellationToken) =>
        await Project(db.Users.AsNoTracking().Where(u => u.CompanyId == companyId && u.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DirectoryUser>> GetUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        await Project(db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)))
            .ToListAsync(cancellationToken);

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

                // الصلاحيات الفعلية من الأدوار (كما في التوكن): من تُمنح له صلاحية يُعامل بها فوراً في كل الوحدات
                u.UserRoles.SelectMany(ur => ur.Role.Claims)
                    .Where(c => c.ClaimType == SmartRepClaimTypes.Permission)
                    .Select(c => c.ClaimValue!)
                    .Distinct()
                    .ToList()));
}
