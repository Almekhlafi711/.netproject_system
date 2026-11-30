using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.Organization.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Application.Territories;

public sealed record UpdateTerritoryCommand(Guid Id, string Name, string? Description) : ICommand;

internal sealed class UpdateTerritoryValidator : AbstractValidator<UpdateTerritoryCommand>
{
    public UpdateTerritoryValidator()
    {
        RuleFor(c => c.Name).NotEmpty().WithMessage("اسم المنطقة مطلوب.").MaximumLength(150);
        RuleFor(c => c.Description).MaximumLength(500);
    }
}

internal sealed class UpdateTerritoryHandler(IOrganizationDbContext db) : ICommandHandler<UpdateTerritoryCommand>
{
    public async Task<Result> Handle(UpdateTerritoryCommand command, CancellationToken cancellationToken)
    {
        var territory = await db.Territories.FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (territory is null)
        {
            return Result.Failure(OrganizationErrors.TerritoryNotFound);
        }

        territory.Update(command.Name, command.Description);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
