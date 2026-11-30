using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Users;

public sealed record DeviceResponse(
    Guid Id, string DeviceId, string? DeviceName, string Platform, bool IsApproved, bool IsBlocked, DateTime FirstSeenUtc, DateTime LastSeenUtc);

public sealed record GetUserDevicesQuery(Guid UserId) : IQuery<IReadOnlyList<DeviceResponse>>;

internal sealed class GetUserDevicesHandler(IIdentityDbContext db, ICurrentUser currentUser)
    : IQueryHandler<GetUserDevicesQuery, IReadOnlyList<DeviceResponse>>
{
    public async Task<Result<IReadOnlyList<DeviceResponse>>> Handle(GetUserDevicesQuery query, CancellationToken cancellationToken)
    {
        var companyId = currentUser.Scope.CompanyId;
        if (!await db.Users.AnyAsync(u => u.Id == query.UserId && u.CompanyId == companyId, cancellationToken))
        {
            return IdentityErrors.UserNotFound;
        }

        var devices = await db.UserDevices.AsNoTracking()
            .Where(d => d.UserId == query.UserId)
            .OrderByDescending(d => d.LastSeenUtc)
            .Select(d => new DeviceResponse(d.Id, d.DeviceId, d.DeviceName, d.Platform, d.IsApproved, d.IsBlocked, d.FirstSeenUtc, d.LastSeenUtc))
            .ToListAsync(cancellationToken);
        return devices;
    }
}
