using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Users;

// إدارة المستخدمين (UC-03): إنشاء، قائمة، تعديل الأدوار والنطاق، الإيقاف والتفعيل.
// كل تغيير أمني يغيّر بصمة الأمان، فتُرفض توكنات المستخدم القديمة فوراً (NFR-05).

public sealed record UserListItem(
    Guid Id, string UserName, string FullName, string? Email, string? PhoneNumber, IReadOnlyList<string> Roles,
    string ScopeLevel, Guid? BranchId, Guid? TeamId, Guid? WarehouseId, bool IsActive, bool IsLockedOut, bool MustChangePassword, DateTime? LastLoginAtUtc);

public sealed record GetUsersQuery(PageRequest Page, bool? IsActive, string? Role) : IQuery<PagedResult<UserListItem>>;

internal sealed class GetUsersHandler(IIdentityDbContext db, ICurrentUser currentUser, TimeProvider timeProvider)
    : IQueryHandler<GetUsersQuery, PagedResult<UserListItem>>
{
    public async Task<Result<PagedResult<UserListItem>>> Handle(GetUsersQuery query, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var companyId = currentUser.Scope.CompanyId;

        // المسؤول يرى مستخدمي شركته فقط
        var users = db.Users.AsNoTracking().Where(u => u.CompanyId == companyId);

        if (query.IsActive is { } isActive)
        {
            users = users.Where(u => u.IsActive == isActive);
        }

        if (!string.IsNullOrWhiteSpace(query.Role))
        {
            users = users.Where(u => u.UserRoles.Any(ur => ur.Role.Name == query.Role));
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            users = users.Where(u => u.UserName!.Contains(term) || u.FullName.Contains(term) || u.PhoneNumber!.Contains(term));
        }

        var total = await users.CountAsync(cancellationToken);
        var rows = await users
            .OrderBy(u => u.FullName)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .Select(u => new
            {
                u.Id,
                u.UserName,
                u.FullName,
                u.Email,
                u.PhoneNumber,
                u.ScopeLevel,
                u.BranchId,
                u.TeamId,
                u.WarehouseId,
                u.IsActive,
                u.LockoutEnd,
                u.MustChangePassword,
                u.LastLoginAtUtc,
                Roles = u.UserRoles.Select(ur => ur.Role.Name!).ToList(),
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(u => new UserListItem(
            u.Id, u.UserName!, u.FullName, u.Email, u.PhoneNumber, u.Roles, ((ScopeLevel)u.ScopeLevel).ToString(),
            u.BranchId, u.TeamId, u.WarehouseId, u.IsActive, u.LockoutEnd > now, u.MustChangePassword, u.LastLoginAtUtc)).ToList();

        return new PagedResult<UserListItem>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}
