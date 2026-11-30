using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.Organization.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Application.Teams;

public sealed record DeactivateTeamCommand(Guid Id) : ICommand;

/// <summary>إيقاف فريق فارغ فقط: الفريق نطاق بيانات، وإيقافه وفيه أعضاء يتركهم بلا مشرف ولا نطاق.</summary>
internal sealed class DeactivateTeamHandler(IOrganizationDbContext db, IUserDirectory users, ICurrentUser user) : ICommandHandler<DeactivateTeamCommand>
{
    public async Task<Result> Handle(DeactivateTeamCommand command, CancellationToken cancellationToken)
    {
        var team = await db.Teams.FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (team is null)
        {
            return Result.Failure(OrganizationErrors.TeamNotFound);
        }

        if (!team.IsActive)
        {
            return Result.Failure(OrganizationErrors.AlreadyInactive);
        }

        var members = (await users.GetCompanyUsersAsync(user.Scope.CompanyId!.Value, cancellationToken)).Count(u => u.TeamId == team.Id);
        if (members > 0)
        {
            return Result.Failure(OrganizationErrors.TeamHasMembers(members));
        }

        team.Deactivate();
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
