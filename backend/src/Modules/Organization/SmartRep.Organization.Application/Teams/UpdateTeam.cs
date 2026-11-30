using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.Organization.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Application.Teams;

public sealed record UpdateTeamCommand(Guid Id, string Name, Guid? TerritoryId) : ICommand;

internal sealed class UpdateTeamValidator : AbstractValidator<UpdateTeamCommand>
{
    public UpdateTeamValidator() => RuleFor(c => c.Name).NotEmpty().WithMessage("اسم الفريق مطلوب.").MaximumLength(150);
}

internal sealed class UpdateTeamHandler(IOrganizationDbContext db) : ICommandHandler<UpdateTeamCommand>
{
    public async Task<Result> Handle(UpdateTeamCommand command, CancellationToken cancellationToken)
    {
        var team = await db.Teams.FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (team is null)
        {
            return Result.Failure(OrganizationErrors.TeamNotFound);
        }

        if (command.TerritoryId is { } territoryId
            && !await db.Territories.AnyAsync(t => t.Id == territoryId && t.BranchId == team.BranchId && t.IsActive, cancellationToken))
        {
            return Result.Failure(OrganizationErrors.TerritoryNotInBranch);
        }

        team.Update(command.Name, command.TerritoryId);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
