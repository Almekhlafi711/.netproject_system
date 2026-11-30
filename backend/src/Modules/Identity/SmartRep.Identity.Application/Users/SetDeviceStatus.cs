using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Users;

/// <summary>اعتماد جهاز أو حظره (مثل فقدان هاتف المندوب). الحظر يُبطل جلسات الجهاز فوراً.</summary>
public sealed record SetDeviceStatusCommand(Guid UserId, Guid DeviceRecordId, bool IsApproved, bool IsBlocked) : ICommand;

internal sealed class SetDeviceStatusHandler(IIdentityDbContext db, ICurrentUser currentUser, TimeProvider timeProvider)
    : ICommandHandler<SetDeviceStatusCommand>
{
    public async Task<Result> Handle(SetDeviceStatusCommand command, CancellationToken cancellationToken)
    {
        var companyId = currentUser.Scope.CompanyId;
        if (!await db.Users.AnyAsync(u => u.Id == command.UserId && u.CompanyId == companyId, cancellationToken))
        {
            return Result.Failure(IdentityErrors.UserNotFound);
        }

        var device = await db.UserDevices
            .FirstOrDefaultAsync(d => d.Id == command.DeviceRecordId && d.UserId == command.UserId, cancellationToken);
        if (device is null)
        {
            return Result.Failure(Error.NotFound("Identity.DeviceNotFound", "الجهاز غير موجود."));
        }

        device.IsApproved = command.IsApproved;
        device.IsBlocked = command.IsBlocked;

        if (command.IsBlocked)
        {
            var now = timeProvider.GetUtcNow().UtcDateTime;
            var tokens = await db.RefreshTokens
                .Where(t => t.UserId == command.UserId && t.DeviceId == device.DeviceId && t.RevokedAtUtc == null)
                .ToListAsync(cancellationToken);
            foreach (var token in tokens)
            {
                token.Revoke(now, "device-blocked");
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
