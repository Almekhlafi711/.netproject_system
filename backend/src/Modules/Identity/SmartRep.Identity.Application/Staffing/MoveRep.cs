using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Staffing;

public sealed record MoveRepCommand(Guid RepId, Guid? TeamId, string? Reason) : ICommand;

internal sealed class MoveRepValidator : AbstractValidator<MoveRepCommand>
{
    public MoveRepValidator()
    {
        RuleFor(c => c.RepId).NotEmpty();
        RuleFor(c => c.Reason).MaximumLength(300);
    }
}

/// <summary>نقل مندوب إلى فريق (أو إخراجه من فريقه): عملاؤه وخططه المفتوحة وطلباته المعلّقة تنتقل معه للمشرف الجديد.</summary>
internal sealed class MoveRepHandler(
    IIdentityDbContext db, ICurrentUser user, IOrganizationDirectory organization, StaffingService staffing, StaffingEffects effects)
    : ICommandHandler<MoveRepCommand>
{
    public async Task<Result> Handle(MoveRepCommand command, CancellationToken cancellationToken)
    {
        var rep = await db.Users.Include(u => u.UserRoles).ThenInclude(r => r.Role)
            .FirstOrDefaultAsync(u => u.Id == command.RepId && u.CompanyId == user.Scope.CompanyId, cancellationToken);
        if (rep is null || !rep.IsActive || rep.BranchId is null || !rep.UserRoles.Any(r => r.Role.Name == Roles.SalesRep))
        {
            return Result.Failure(IdentityErrors.NotARep);
        }

        var branch = StaffingScope.Branch(user, rep.BranchId);
        if (branch.IsFailure)
        {
            return Result.Failure(branch.Error);
        }

        var oldTeam = rep.TeamId;
        if (command.TeamId is { } teamId)
        {
            var team = await organization.GetTeamAsync(teamId, cancellationToken);
            if (team is null || !team.IsActive)
            {
                return Result.Failure(IdentityErrors.TeamNotFound);
            }

            // D4: لا نقل إلى فريق في فرع أوقفه الـ ERP
            if ((await organization.GetBranchAsync(team.BranchId, cancellationToken)) is not { IsActive: true })
            {
                return Result.Failure(IdentityErrors.BranchInactive);
            }

            if (team.BranchId != rep.BranchId)
            {
                return Result.Failure(IdentityErrors.TeamInOtherBranch);
            }
        }

        if (!staffing.ChangeTeam(rep, command.TeamId, StaffingKinds.Rep, command.Reason))
        {
            return Result.Success();
        }

        await db.SaveChangesAsync(cancellationToken);
        await effects.AfterChangeAsync(rep, oldTeam, command.TeamId, cancellationToken);
        return Result.Success();
    }
}
