using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Users;

public sealed record SetUserActiveCommand(Guid UserId, bool IsActive) : ICommand;

internal sealed class SetUserActiveHandler(
    UserManager<AppUser> userManager,
    IIdentityDbContext db,
    ICurrentUser currentUser,
    ISecurityStampCache stampCache,
    ISessionSignal sessions,
    TimeProvider timeProvider) : ICommandHandler<SetUserActiveCommand>
{
    public async Task<Result> Handle(SetUserActiveCommand command, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(command.UserId.ToString());
        if (user is null || user.CompanyId != currentUser.Scope.CompanyId)
        {
            return Result.Failure(IdentityErrors.UserNotFound);
        }

        if (command.UserId == currentUser.UserId && !command.IsActive)
        {
            return Result.Failure(Error.BusinessRule("Identity.CannotDisableSelf", "لا يمكنك إيقاف حسابك بنفسك."));
        }

        user.IsActive = command.IsActive;
        await userManager.UpdateAsync(user);

        if (!command.IsActive)
        {
            // الإيقاف يسري فوراً: نُبطل كل توكنات التجديد ونغيّر البصمة لرفض توكنات الوصول الحالية
            var now = timeProvider.GetUtcNow().UtcDateTime;
            var tokens = await db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAtUtc == null).ToListAsync(cancellationToken);
            foreach (var token in tokens)
            {
                token.Revoke(now, "user-disabled");
            }

            await db.SaveChangesAsync(cancellationToken);
            await userManager.UpdateSecurityStampAsync(user);
            await stampCache.InvalidateAsync(user.Id, cancellationToken);

            // متصفحه المفتوح يحاول التجديد فيُرفض فيخرج فوراً
            await sessions.SessionChangedAsync([user.Id], "disabled", cancellationToken);
        }

        return Result.Success();
    }
}
