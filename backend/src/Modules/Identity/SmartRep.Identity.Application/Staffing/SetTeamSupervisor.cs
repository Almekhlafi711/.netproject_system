using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Staffing;

public sealed record SetTeamSupervisorCommand(Guid TeamId, Guid? SupervisorId, string? Reason) : ICommand;

/// <summary>
/// تكليف مشرف بقيادة فريق: المشرف يقود فريقاً واحداً (نطاقه)، فإن كان يقود غيره يُنقل منه ويبقى ذاك الفريق بلا مشرف
/// حتى يُكلَّف غيره، والمشرف السابق لهذا الفريق يخرج منه. null = إعفاء الفريق من مشرفه.
/// </summary>
internal sealed class SetTeamSupervisorHandler(
    IIdentityDbContext db, ICurrentUser user, IOrganizationDirectory organization, StaffingService staffing, StaffingEffects effects)
    : ICommandHandler<SetTeamSupervisorCommand>
{
    public async Task<Result> Handle(SetTeamSupervisorCommand command, CancellationToken cancellationToken)
    {
        var team = await organization.GetTeamAsync(command.TeamId, cancellationToken);
        if (team is null || !team.IsActive || team.CompanyId != user.Scope.CompanyId)
        {
            return Result.Failure(IdentityErrors.TeamNotFound);
        }

        // D4: لا تكليف في فرع أوقفه الـ ERP
        if ((await organization.GetBranchAsync(team.BranchId, cancellationToken)) is not { IsActive: true })
        {
            return Result.Failure(IdentityErrors.BranchInactive);
        }

        var branch = StaffingScope.Branch(user, team.BranchId);
        if (branch.IsFailure)
        {
            return Result.Failure(branch.Error);
        }

        var supervisors = await db.Users.Include(u => u.UserRoles).ThenInclude(r => r.Role)
            .Where(u => u.CompanyId == user.Scope.CompanyId && u.UserRoles.Any(r => r.Role.Name == Roles.FieldSupervisor))
            .Where(u => u.TeamId == command.TeamId || u.Id == command.SupervisorId)
            .ToListAsync(cancellationToken);

        AppUser? incoming = null;
        if (command.SupervisorId is { } supervisorId)
        {
            incoming = supervisors.FirstOrDefault(s => s.Id == supervisorId);
            if (incoming is null || !incoming.IsActive)
            {
                return Result.Failure(IdentityErrors.NotASupervisor);
            }

            if (incoming.BranchId != team.BranchId)
            {
                return Result.Failure(IdentityErrors.TeamInOtherBranch);
            }
        }

        var changed = new List<(AppUser User, Guid? From, Guid? To)>();
        foreach (var outgoing in supervisors.Where(s => s.TeamId == command.TeamId && s.Id != command.SupervisorId))
        {
            var from = outgoing.TeamId;
            if (staffing.ChangeTeam(outgoing, null, StaffingKinds.Supervisor, command.Reason ?? "تكليف مشرف آخر بقيادة الفريق"))
            {
                changed.Add((outgoing, from, null));
            }
        }

        if (incoming is not null)
        {
            var from = incoming.TeamId;
            if (staffing.ChangeTeam(incoming, command.TeamId, StaffingKinds.Supervisor, command.Reason))
            {
                changed.Add((incoming, from, command.TeamId));
            }
        }

        if (changed.Count == 0)
        {
            return Result.Success();
        }

        await db.SaveChangesAsync(cancellationToken);
        foreach (var (person, from, to) in changed)
        {
            await effects.AfterChangeAsync(person, from, to, cancellationToken);
        }

        return Result.Success();
    }
}
