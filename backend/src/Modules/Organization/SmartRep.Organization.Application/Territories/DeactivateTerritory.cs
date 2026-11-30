using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.Organization.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Application.Territories;

public sealed record DeactivateTerritoryCommand(Guid Id) : ICommand;

internal sealed class DeactivateTerritoryHandler(IOrganizationDbContext db) : ICommandHandler<DeactivateTerritoryCommand>
{
    public async Task<Result> Handle(DeactivateTerritoryCommand command, CancellationToken cancellationToken)
    {
        var territory = await db.Territories.FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (territory is null)
        {
            return Result.Failure(OrganizationErrors.TerritoryNotFound);
        }

        if (!territory.IsActive)
        {
            return Result.Failure(OrganizationErrors.AlreadyInactive);
        }

        if (await db.Teams.AnyAsync(t => t.TerritoryId == territory.Id && t.IsActive, cancellationToken))
        {
            return Result.Failure(OrganizationErrors.TerritoryHasTeams);
        }

        territory.Deactivate();
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
