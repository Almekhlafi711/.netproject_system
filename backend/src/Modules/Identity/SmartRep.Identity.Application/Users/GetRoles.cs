using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Users;

// الأدوار وصلاحياتها الأساسية (للعرض فقط: ثابتة بالكود، ADR-0006)، فهرس الصلاحيات، وإدارة أجهزة المستخدمين.

public sealed record RoleResponse(Guid Id, string Name, string ArabicName, bool IsSystem, IReadOnlyList<string> Permissions, int UsersCount);

public sealed record GetRolesQuery : IQuery<IReadOnlyList<RoleResponse>>;

internal sealed class GetRolesHandler(IIdentityDbContext db) : IQueryHandler<GetRolesQuery, IReadOnlyList<RoleResponse>>
{
    public async Task<Result<IReadOnlyList<RoleResponse>>> Handle(GetRolesQuery query, CancellationToken cancellationToken)
    {
        var roles = await db.Roles.AsNoTracking()
            .OrderBy(r => r.Name)
            .Select(r => new RoleResponse(
                r.Id,
                r.Name!,
                r.ArabicName,
                r.IsSystem,
                r.Claims.Where(c => c.ClaimType == SmartRepClaimTypes.Permission).Select(c => c.ClaimValue!).ToList(),
                r.UserRoles.Count))
            .ToListAsync(cancellationToken);
        return roles;
    }
}
