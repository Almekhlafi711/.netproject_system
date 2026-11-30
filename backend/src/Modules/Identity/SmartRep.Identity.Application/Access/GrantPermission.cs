using System.Runtime.ExceptionServices;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Application.Users;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Access;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Access;

public sealed record GrantPermissionCommand(Guid UserId, string Permission, string Reason, DateTime? ExpiresAtUtc) : ICommand<Guid>;

internal sealed class GrantPermissionValidator : AbstractValidator<GrantPermissionCommand>
{
    public GrantPermissionValidator()
    {
        RuleFor(c => c.Permission).NotEmpty().WithMessage("الصلاحية مطلوبة.").MaximumLength(PermissionGrant.PermissionMaxLength);
        RuleFor(c => c.Reason).NotEmpty().WithMessage("سبب المنح مطلوب.")
            .Must(r => r.Trim().Length is >= PermissionGrant.ReasonMinLength and <= PermissionGrant.ReasonMaxLength)
            .WithMessage($"سبب المنح من {PermissionGrant.ReasonMinLength} إلى {PermissionGrant.ReasonMaxLength} حرف.");
    }
}

internal sealed class GrantPermissionHandler(
    IIdentityDbContext db,
    ICurrentUser currentUser,
    EffectivePermissions effective,
    ISecurityStampCache stampCache,
    ISessionSignal sessions,
    TimeProvider timeProvider) : ICommandHandler<GrantPermissionCommand, Guid>
{
    public async Task<Result<Guid>> Handle(GrantPermissionCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Scope.CompanyId is not { } companyId)
        {
            return IdentityErrors.UserNotFound;
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == command.UserId && u.CompanyId == companyId, cancellationToken);
        if (user is null)
        {
            return IdentityErrors.UserNotFound;
        }

        if (!user.IsActive)
        {
            return IdentityErrors.GranteeInactive;
        }

        var permission = command.Permission.Trim();
        var access = await effective.OfUserAsync(user.Id, cancellationToken);
        var guard = AccessPolicyGuard.ValidateGrant(
            currentUser.UserId, user.Id, access.Roles, access.Basic, [.. access.Additional.Select(g => g.Permission)], permission);
        if (guard.IsFailure)
        {
            return guard.Error;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var issued = PermissionGrant.Issue(
            companyId, user.Id, permission, command.Reason, command.ExpiresAtUtc,
            currentUser.UserId, currentUser.FullName ?? currentUser.UserName ?? "—", now);
        if (issued.IsFailure)
        {
            return issued.Error;
        }

        // منح «سارٍ» تجاوز مدته ولم تسجله المهمة الدورية بعد: يُسجَّل منتهياً أولاً فيخلو مكانه في الفهرس الفريد
        var lapsed = await db.PermissionGrants.FirstOrDefaultAsync(
            g => g.UserId == user.Id && g.Permission == permission && g.Status == PermissionGrantStatus.Active, cancellationToken);
        if (lapsed is not null && lapsed.Expire(now))
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        db.PermissionGrants.Add(issued.Value);
        user.SecurityStamp = Guid.NewGuid().ToString("N");

        // مانحان معاً للصلاحية نفسها: الفهرس الفريد على المنح السارية يرفض الثاني
        DbUpdateException? failure = null;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            failure = exception;
        }

        if (failure is not null)
        {
            if (await db.PermissionGrants.AsNoTracking().AnyAsync(
                    g => g.UserId == user.Id && g.Permission == permission && g.Status == PermissionGrantStatus.Active, cancellationToken))
            {
                return IdentityErrors.AlreadyGranted(permission);
            }

            ExceptionDispatchInfo.Throw(failure);
        }

        await SessionChange.NotifyAsync(stampCache, sessions, user.Id, cancellationToken);
        return issued.Value.Id;
    }
}
