using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Application.Users;
using SmartRep.Identity.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Access;

public sealed record GetUserPermissionsQuery(Guid UserId) : IQuery<UserPermissionsResponse>;

internal sealed class GetUserPermissionsHandler(
    IIdentityDbContext db, ICurrentUser currentUser, EffectivePermissions effective, TimeProvider timeProvider)
    : IQueryHandler<GetUserPermissionsQuery, UserPermissionsResponse>
{
    public async Task<Result<UserPermissionsResponse>> Handle(GetUserPermissionsQuery query, CancellationToken cancellationToken)
    {
        var companyId = currentUser.Scope.CompanyId;
        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == query.UserId && u.CompanyId == companyId && companyId != null)
            .Select(u => new { u.Id, u.UserName, u.FullName, u.IsActive })
            .FirstOrDefaultAsync(cancellationToken);
        if (user is null)
        {
            return IdentityErrors.UserNotFound;
        }

        var access = await effective.OfUserAsync(user.Id, cancellationToken);
        var activeIds = access.Additional.Select(g => g.Id).ToList();
        var additional = await PermissionGrantList.ProjectAsync(
            db, db.PermissionGrants.Where(g => activeIds.Contains(g.Id)), timeProvider.GetUtcNow().UtcDateTime, cancellationToken);

        var activeCodes = access.Additional.Select(g => g.Permission).ToList();
        IReadOnlyList<string> grantable = !user.IsActive || !currentUser.HasPermission(Permissions.Identity.PermissionsGrant)
            ? []
            : [.. Permissions.All.Select(p => p.Code).Where(code => AccessPolicyGuard
                .ValidateGrant(currentUser.UserId, user.Id, access.Roles, access.Basic, activeCodes, code).IsSuccess)];

        return new UserPermissionsResponse(
            user.Id, user.UserName!, user.FullName, user.IsActive, access.Roles, [.. access.Basic.Order(StringComparer.Ordinal)],
            additional, access.Permissions, grantable);
    }
}
