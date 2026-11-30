using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.Organization.Domain;
using SmartRep.Organization.Domain.Teams;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Application.Teams;

public sealed record CreateTeamCommand(Guid BranchId, Guid? TerritoryId, string Code, string Name) : ICommand<Guid>;

internal sealed class CreateTeamValidator : AbstractValidator<CreateTeamCommand>
{
    public CreateTeamValidator()
    {
        RuleFor(c => c.BranchId).NotEmpty().WithMessage("الفرع مطلوب.");
        RuleFor(c => c.Code).NotEmpty().WithMessage("رمز الفريق مطلوب.")
            .MaximumLength(CodeFormat.MaxLength)
            .Matches("^[A-Za-z0-9-]+$").WithMessage("رمز الفريق يقبل الحروف اللاتينية والأرقام والشرطة فقط.");
        RuleFor(c => c.Name).NotEmpty().WithMessage("اسم الفريق مطلوب.").MaximumLength(150);
    }
}

internal sealed class CreateTeamHandler(IOrganizationDbContext db) : ICommandHandler<CreateTeamCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateTeamCommand command, CancellationToken cancellationToken)
    {
        var companyId = await db.Branches
            .Where(b => b.Id == command.BranchId && b.IsActive)
            .Select(b => (Guid?)b.CompanyId)
            .FirstOrDefaultAsync(cancellationToken);
        if (companyId is null)
        {
            return OrganizationErrors.BranchNotFound;
        }

        // المنطقة (إن حُددت) يجب أن تتبع نفس الفرع، وإلا تختلط المسؤوليات بين الفروع
        if (command.TerritoryId is { } territoryId)
        {
            var territory = await db.Territories.AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == territoryId, cancellationToken);
            if (territory is null)
            {
                return OrganizationErrors.TerritoryNotFound;
            }

            if (territory.BranchId != command.BranchId)
            {
                return OrganizationErrors.TerritoryNotInBranch;
            }
        }

        var code = CodeFormat.Normalize(command.Code);
        if (await db.Teams.IgnoreQueryFilters([QueryFilters.DataScope])
                .AnyAsync(t => t.BranchId == command.BranchId && t.Code == code, cancellationToken))
        {
            return OrganizationErrors.DuplicateCode("فريق", code);
        }

        var team = Team.Create(companyId.Value, command.BranchId, command.TerritoryId, command.Code, command.Name);
        db.Teams.Add(team);
        await db.SaveChangesAsync(cancellationToken);
        return team.Id;
    }
}
