using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Application.Access;
using SmartRep.Identity.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Auth;

public sealed record GetCurrentUserQuery : IQuery<UserProfile>;

internal sealed class GetCurrentUserHandler(IIdentityDbContext db, ICurrentUser currentUser, EffectivePermissions effectivePermissions)
    : IQueryHandler<GetCurrentUserQuery, UserProfile>
{
    public async Task<Result<UserProfile>> Handle(GetCurrentUserQuery query, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return IdentityErrors.UserNotFound;
        }

        var access = await effectivePermissions.OfUserAsync(userId, cancellationToken);
        return new UserProfile(
            user.Id, user.UserName!, user.FullName, access.Roles, access.Permissions, ((ScopeLevel)user.ScopeLevel).ToString(),
            user.CompanyId, user.BranchId, user.TeamId, user.WarehouseId, user.MustChangePassword);
    }
}

// تغيير كلمة المرور من المستخدم نفسه. يغيّر بصمة الأمان فتُبطل جلساته على الأجهزة الأخرى.
