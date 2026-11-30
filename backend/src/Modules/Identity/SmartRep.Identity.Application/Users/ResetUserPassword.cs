using Microsoft.AspNetCore.Identity;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Users;

/// <summary>إعادة تعيين كلمة مرور مستخدم نسيها (من المسؤول)، مع إلزامه بتغييرها عند الدخول.</summary>
public sealed record ResetUserPasswordCommand(Guid UserId, string TemporaryPassword) : ICommand;

internal sealed class ResetUserPasswordHandler(
    UserManager<AppUser> userManager,
    ICurrentUser currentUser,
    ISecurityStampCache stampCache) : ICommandHandler<ResetUserPasswordCommand>
{
    public async Task<Result> Handle(ResetUserPasswordCommand command, CancellationToken cancellationToken)
    {
        if (command.UserId == currentUser.UserId)
        {
            return Result.Failure(IdentityErrors.CannotResetOwnPassword);
        }

        var user = await userManager.FindByIdAsync(command.UserId.ToString());
        if (user is null || user.CompanyId != currentUser.Scope.CompanyId)
        {
            return Result.Failure(IdentityErrors.UserNotFound);
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var result = await userManager.ResetPasswordAsync(user, token, command.TemporaryPassword);
        if (!result.Succeeded)
        {
            return Result.Failure(IdentityErrors.PasswordRejected(string.Join(" ", result.Errors.Select(e => e.Description))));
        }

        user.MustChangePassword = true;
        await userManager.SetLockoutEndDateAsync(user, null);
        await userManager.UpdateAsync(user);
        await stampCache.InvalidateAsync(user.Id, cancellationToken);
        return Result.Success();
    }
}
