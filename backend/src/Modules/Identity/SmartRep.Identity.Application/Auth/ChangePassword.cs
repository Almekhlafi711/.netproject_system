using FluentValidation;
using Microsoft.AspNetCore.Identity;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Auth;

public sealed record ChangePasswordCommand(string CurrentPassword, string NewPassword) : ICommand;

internal sealed class ChangePasswordValidator : AbstractValidator<ChangePasswordCommand>
{
    public ChangePasswordValidator()
    {
        RuleFor(c => c.CurrentPassword).NotEmpty().WithMessage("كلمة المرور الحالية مطلوبة.");
        RuleFor(c => c.NewPassword).NotEmpty().WithMessage("كلمة المرور الجديدة مطلوبة.")
            .MinimumLength(10).WithMessage("كلمة المرور يجب ألا تقل عن 10 أحرف.")
            .MaximumLength(128)
            .NotEqual(c => c.CurrentPassword).WithMessage("كلمة المرور الجديدة يجب أن تختلف عن الحالية.");
    }
}

internal sealed class ChangePasswordHandler(
    UserManager<AppUser> userManager,
    ICurrentUser currentUser,
    ISecurityStampCache stampCache) : ICommandHandler<ChangePasswordCommand>
{
    public async Task<Result> Handle(ChangePasswordCommand command, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(currentUser.UserId.ToString());
        if (user is null)
        {
            return Result.Failure(IdentityErrors.UserNotFound);
        }

        // ChangePasswordAsync يتحقق من الحالية ويطبق قواعد قوة كلمة المرور ويغيّر بصمة الأمان
        var result = await userManager.ChangePasswordAsync(user, command.CurrentPassword, command.NewPassword);
        if (!result.Succeeded)
        {
            return Result.Failure(IdentityErrors.PasswordRejected(string.Join(" ", result.Errors.Select(e => e.Description))));
        }

        user.MustChangePassword = false;
        await userManager.UpdateAsync(user);
        await stampCache.InvalidateAsync(user.Id, cancellationToken);
        return Result.Success();
    }
}
