using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.Organization.Domain;
using SmartRep.Organization.Domain.Territories;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Application.Territories;

public sealed record CreateTerritoryCommand(Guid BranchId, string Code, string Name, string? Description) : ICommand<Guid>;

internal sealed class CreateTerritoryValidator : AbstractValidator<CreateTerritoryCommand>
{
    public CreateTerritoryValidator()
    {
        RuleFor(c => c.BranchId).NotEmpty().WithMessage("الفرع مطلوب.");
        RuleFor(c => c.Code).NotEmpty().WithMessage("رمز المنطقة مطلوب.")
            .MaximumLength(CodeFormat.MaxLength)
            .Matches("^[A-Za-z0-9-]+$").WithMessage("رمز المنطقة يقبل الحروف اللاتينية والأرقام والشرطة فقط.");
        RuleFor(c => c.Name).NotEmpty().WithMessage("اسم المنطقة مطلوب.").MaximumLength(150);
        RuleFor(c => c.Description).MaximumLength(500);
    }
}

internal sealed class CreateTerritoryHandler(IOrganizationDbContext db) : ICommandHandler<CreateTerritoryCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateTerritoryCommand command, CancellationToken cancellationToken)
    {
        // الفرع يجب أن يكون ضمن نطاق المستخدم (المرشح مفعّل هنا عمداً)
        var companyId = await db.Branches
            .Where(b => b.Id == command.BranchId && b.IsActive)
            .Select(b => (Guid?)b.CompanyId)
            .FirstOrDefaultAsync(cancellationToken);
        if (companyId is null)
        {
            return OrganizationErrors.BranchNotFound;
        }

        var code = CodeFormat.Normalize(command.Code);
        var duplicate = await db.Territories.IgnoreQueryFilters([QueryFilters.DataScope])
            .AnyAsync(t => t.BranchId == command.BranchId && t.Code == code, cancellationToken);
        if (duplicate)
        {
            return OrganizationErrors.DuplicateCode("منطقة", code);
        }

        var territory = Territory.Create(companyId.Value, command.BranchId, command.Code, command.Name, command.Description);
        db.Territories.Add(territory);
        await db.SaveChangesAsync(cancellationToken);
        return territory.Id;
    }
}
