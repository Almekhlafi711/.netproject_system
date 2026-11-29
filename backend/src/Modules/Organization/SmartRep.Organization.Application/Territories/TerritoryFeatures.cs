using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.Organization.Domain;
using SmartRep.Organization.Domain.Territories;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Application.Territories;

// المناطق البيعية داخل الفروع (FR-01).

public sealed record TerritoryResponse(Guid Id, Guid BranchId, string BranchName, string Code, string Name, string? Description, bool IsActive);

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

public sealed record GetTerritoriesQuery(PageRequest Page, Guid? BranchId) : IQuery<PagedResult<TerritoryResponse>>;

internal sealed class GetTerritoriesHandler(IOrganizationDbContext db)
    : IQueryHandler<GetTerritoriesQuery, PagedResult<TerritoryResponse>>
{
    public async Task<Result<PagedResult<TerritoryResponse>>> Handle(GetTerritoriesQuery query, CancellationToken cancellationToken)
    {
        // ربط (Join) داخل نفس الوحدة لجلب اسم الفرع مع المنطقة في استعلام واحد
        var rows = from t in db.Territories.AsNoTracking()
                   join b in db.Branches.AsNoTracking() on t.BranchId equals b.Id
                   select new { t, b.Name };

        if (query.BranchId is { } branchId)
        {
            rows = rows.Where(r => r.t.BranchId == branchId);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            rows = rows.Where(r => r.t.Name.Contains(term) || r.t.Code.Contains(term));
        }

        var total = await rows.CountAsync(cancellationToken);
        var items = await rows
            .OrderBy(r => r.t.Code)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .Select(r => new TerritoryResponse(r.t.Id, r.t.BranchId, r.Name, r.t.Code, r.t.Name, r.t.Description, r.t.IsActive))
            .ToListAsync(cancellationToken);

        return new PagedResult<TerritoryResponse>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}
