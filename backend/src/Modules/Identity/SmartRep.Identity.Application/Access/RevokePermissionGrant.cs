using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Access;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Access;

public sealed record RevokePermissionGrantCommand(Guid GrantId, string Reason) : ICommand;

internal sealed class RevokePermissionGrantValidator : AbstractValidator<RevokePermissionGrantCommand>
{
    public RevokePermissionGrantValidator() =>
        RuleFor(c => c.Reason).NotEmpty().WithMessage("سبب السحب مطلوب.")
            .Must(r => r.Trim().Length is >= PermissionGrant.ReasonMinLength and <= PermissionGrant.ReasonMaxLength)
            .WithMessage($"سبب السحب من {PermissionGrant.ReasonMinLength} إلى {PermissionGrant.ReasonMaxLength} حرف.");
}

internal sealed class RevokePermissionGrantHandler(
    IIdentityDbContext db,
    ICurrentUser currentUser,
    ISecurityStampCache stampCache,
    ISessionSignal sessions,
    TimeProvider timeProvider) : ICommandHandler<RevokePermissionGrantCommand>
{
    public async Task<Result> Handle(RevokePermissionGrantCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Scope.CompanyId is not { } companyId)
        {
            return Result.Failure(IdentityErrors.GrantNotFound);
        }

        var grant = await db.PermissionGrants.FirstOrDefaultAsync(g => g.Id == command.GrantId && g.CompanyId == companyId, cancellationToken);
        if (grant is null)
        {
            return Result.Failure(IdentityErrors.GrantNotFound);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var revoked = grant.Revoke(currentUser.UserId, currentUser.FullName ?? currentUser.UserName ?? "—", command.Reason, now);
        if (revoked.IsFailure)
        {
            return revoked;
        }

        var user = await db.Users.FirstAsync(u => u.Id == grant.UserId, cancellationToken);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync(cancellationToken);

        await SessionChange.NotifyAsync(stampCache, sessions, user.Id, cancellationToken);
        return Result.Success();
    }
}
