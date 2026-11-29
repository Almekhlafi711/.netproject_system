using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Application.Shared;
using SmartRep.Customers.Domain;
using SmartRep.Customers.Domain.Partners;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Partners;

// ============================================================================
// الموزعون والوكلاء (FR-05): المنطقة والشروط التجارية (الخصم التجاري، شرائح الحوافز، آجال السداد، العقد).
// ============================================================================

/// <summary>حالة العقد محسوبة من تاريخه: ساري، أو ينتهي خلال 30 يوماً، أو منتهٍ.</summary>
public enum ContractState
{
    Active = 0,
    Expiring = 1,
    Expired = 2,
}

public sealed record IncentiveTierResponse(decimal MinQuantity, decimal BonusPercent);

public sealed record PartnerResponse(
    Guid Id, string Code, string Name, PartnerKind Kind, Guid BranchId, string? BranchName, Guid? TerritoryId, string? TerritoryName,
    string? ContactPerson, string? Phone, string? City, string? Address,
    decimal TradeDiscountPercent, int PaymentTermDays, decimal CreditLimit,
    DateOnly ContractStart, DateOnly? ContractEnd, ContractState ContractState, int? DaysToExpiry,
    string? Notes, bool IsActive, IReadOnlyList<IncentiveTierResponse> Tiers);

public sealed record PartnerInput(
    string Name, PartnerKind Kind, Guid? TerritoryId, string? ContactPerson, string? Phone, string? City, string? Address,
    decimal TradeDiscountPercent, int PaymentTermDays, decimal CreditLimit, DateOnly ContractStart, DateOnly? ContractEnd,
    string? Notes, IReadOnlyList<IncentiveTierInput> Tiers)
{
    public PartnerTerms ToTerms() => new(
        Name, Kind, TerritoryId, ContactPerson, Phone, City, Address,
        TradeDiscountPercent, PaymentTermDays, CreditLimit, ContractStart, ContractEnd, Notes);
}

internal sealed class PartnerInputValidator : AbstractValidator<PartnerInput>
{
    public PartnerInputValidator()
    {
        RuleFor(p => p.Name).NotEmpty().WithMessage("الاسم مطلوب.").MaximumLength(200);
        RuleFor(p => p.Kind).IsInEnum();
        RuleFor(p => p.ContactPerson).MaximumLength(120);
        RuleFor(p => p.Phone).MaximumLength(30);
        RuleFor(p => p.City).MaximumLength(80);
        RuleFor(p => p.Address).MaximumLength(300);
        RuleFor(p => p.TradeDiscountPercent).InclusiveBetween(0, 40).WithMessage("الخصم التجاري بين 0 و40%.");
        RuleFor(p => p.PaymentTermDays).InclusiveBetween(0, 365).WithMessage("أجل السداد بين 0 و365 يوماً.");
        RuleFor(p => p.CreditLimit).GreaterThanOrEqualTo(0).WithMessage("الحد الائتماني لا يكون سالباً.");
        RuleFor(p => p).Must(p => p.ContractEnd is null || p.ContractEnd > p.ContractStart).WithMessage("نهاية العقد بعد بدايته.");
        RuleFor(p => p.Tiers).NotNull().Must(t => t.Count <= 10).WithMessage("عشر شرائح حوافز كحد أقصى.");
        RuleFor(p => p.Notes).MaximumLength(1000);
    }
}

internal static class PartnerMapping
{
    public static PartnerResponse ToResponse(Partner p, IReadOnlyDictionary<Guid, string> names, DateOnly today)
    {
        int? days = p.ContractEnd is { } end ? end.DayNumber - today.DayNumber : null;
        var state = days switch
        {
            < 0 => ContractState.Expired,
            <= 30 => ContractState.Expiring,
            _ => ContractState.Active,
        };

        return new PartnerResponse(
            p.Id, p.Code, p.Name, p.Kind, p.BranchId, names.GetValueOrDefault(p.BranchId), p.TerritoryId,
            p.TerritoryId is { } t ? names.GetValueOrDefault(t) : null, p.ContactPerson, p.Phone, p.City, p.Address,
            p.TradeDiscountPercent, p.PaymentTermDays, p.CreditLimit, p.ContractStart, p.ContractEnd, state, days,
            p.Notes, p.IsActive, p.Tiers.OrderBy(x => x.MinQuantity).Select(x => new IncentiveTierResponse(x.MinQuantity, x.BonusPercent)).ToList());
    }
}

// ---------------------------------------------------------------------------

public sealed record GetPartnersQuery(PartnerKind? Kind, string? Search) : IQuery<IReadOnlyList<PartnerResponse>>;

internal sealed class GetPartnersHandler(ICustomersDbContext db, IOrganizationDirectory organization, TimeProvider time)
    : IQueryHandler<GetPartnersQuery, IReadOnlyList<PartnerResponse>>
{
    public async Task<Result<IReadOnlyList<PartnerResponse>>> Handle(GetPartnersQuery query, CancellationToken cancellationToken)
    {
        var partners = db.Partners.AsNoTracking().Include(p => p.Tiers).AsQueryable();
        if (query.Kind is { } kind)
        {
            partners = partners.Where(p => p.Kind == kind);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            partners = partners.Where(p => p.Name.Contains(term) || p.Code.Contains(term));
        }

        var rows = await partners.OrderBy(p => p.Code).ToListAsync(cancellationToken);
        var names = await organization.GetNamesAsync(
            rows.Select(r => r.BranchId).Concat(rows.Where(r => r.TerritoryId.HasValue).Select(r => r.TerritoryId!.Value)).Distinct().ToList(),
            cancellationToken);
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        return rows.Select(p => PartnerMapping.ToResponse(p, names, today)).ToList();
    }
}

public sealed record CreatePartnerCommand(Guid? BranchId, PartnerInput Partner) : ICommand<Guid>;

internal sealed class CreatePartnerValidator : AbstractValidator<CreatePartnerCommand>
{
    public CreatePartnerValidator() => RuleFor(c => c.Partner).NotNull().SetValidator(new PartnerInputValidator());
}

internal sealed class CreatePartnerHandler(ICustomersDbContext db, Placement placement, ICodeGenerator codes) : ICommandHandler<CreatePartnerCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreatePartnerCommand command, CancellationToken cancellationToken)
    {
        var branch = await placement.ResolveAsync(command.BranchId, command.Partner.TerritoryId, cancellationToken);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        var prefix = command.Partner.Kind == PartnerKind.Distributor ? "D" : "A";
        var code = await codes.NextAsync(branch.Value.CompanyId, prefix, 4, cancellationToken);
        var created = Partner.Create(branch.Value.CompanyId, branch.Value.Id, code, command.Partner.ToTerms(), command.Partner.Tiers);
        if (created.IsFailure)
        {
            return created.Error;
        }

        db.Partners.Add(created.Value);
        await db.SaveChangesAsync(cancellationToken);
        return created.Value.Id;
    }
}

public sealed record UpdatePartnerCommand(Guid Id, PartnerInput Partner) : ICommand;

internal sealed class UpdatePartnerValidator : AbstractValidator<UpdatePartnerCommand>
{
    public UpdatePartnerValidator() => RuleFor(c => c.Partner).NotNull().SetValidator(new PartnerInputValidator());
}

internal sealed class UpdatePartnerHandler(ICustomersDbContext db, Placement placement) : ICommandHandler<UpdatePartnerCommand>
{
    public async Task<Result> Handle(UpdatePartnerCommand command, CancellationToken cancellationToken)
    {
        var partner = await db.Partners.Include(p => p.Tiers).FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (partner is null)
        {
            return Result.Failure(CustomersErrors.PartnerNotFound);
        }

        var branch = await placement.ResolveAsync(partner.BranchId, command.Partner.TerritoryId, cancellationToken);
        if (branch.IsFailure)
        {
            return Result.Failure(branch.Error);
        }

        var result = partner.Update(command.Partner.ToTerms(), command.Partner.Tiers);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

public sealed record SetPartnerActiveCommand(Guid Id, bool Active) : ICommand;

internal sealed class SetPartnerActiveHandler(ICustomersDbContext db) : ICommandHandler<SetPartnerActiveCommand>
{
    public async Task<Result> Handle(SetPartnerActiveCommand command, CancellationToken cancellationToken)
    {
        var partner = await db.Partners.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (partner is null)
        {
            return Result.Failure(CustomersErrors.PartnerNotFound);
        }

        partner.SetActive(command.Active);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
