using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Catalog.Application.Abstractions;
using SmartRep.Catalog.Application.PriceLists;
using SmartRep.Catalog.Domain;
using SmartRep.Catalog.Domain.Discounts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Catalog.Application.Discounts;

// قواعد الخصم الكمي (FR-04).

public sealed record DiscountRuleResponse(
    Guid Id, string Name, DiscountTarget Target, string? Category, Guid? ProductId, string? ProductName,
    decimal MinQuantity, decimal DiscountPercent, DateOnly ValidFrom, DateOnly? ValidTo, bool IsActive, bool IsCurrent);

public sealed record GetDiscountRulesQuery : IQuery<IReadOnlyList<DiscountRuleResponse>>;

internal sealed class GetDiscountRulesHandler(ICatalogDbContext db, TimeProvider time) : IQueryHandler<GetDiscountRulesQuery, IReadOnlyList<DiscountRuleResponse>>
{
    public async Task<Result<IReadOnlyList<DiscountRuleResponse>>> Handle(GetDiscountRulesQuery query, CancellationToken cancellationToken)
    {
        var today = Today.Of(time);
        var rows = await (from r in db.DiscountRules.AsNoTracking()
                          from p in db.Products.AsNoTracking().Where(p => p.Id == r.ProductId).DefaultIfEmpty()
                          orderby r.IsActive descending, r.ValidFrom descending
                          select new { r, ProductName = p == null ? null : p.Name })
            .ToListAsync(cancellationToken);

        return rows.Select(x => new DiscountRuleResponse(
            x.r.Id, x.r.Name, x.r.Target, x.r.Category, x.r.ProductId, x.ProductName, x.r.MinQuantity, x.r.DiscountPercent,
            x.r.ValidFrom, x.r.ValidTo, x.r.IsActive,
            x.r.IsActive && x.r.ValidFrom <= today && (x.r.ValidTo == null || x.r.ValidTo >= today))).ToList();
    }
}

public sealed record CreateDiscountRuleCommand(
    string Name, DiscountTarget Target, string? Category, Guid? ProductId,
    decimal MinQuantity, decimal DiscountPercent, DateOnly ValidFrom, DateOnly? ValidTo) : ICommand<Guid>;

internal sealed class CreateDiscountRuleValidator : AbstractValidator<CreateDiscountRuleCommand>
{
    public CreateDiscountRuleValidator()
    {
        RuleFor(c => c.Name).NotEmpty().WithMessage("اسم القاعدة مطلوب.").MaximumLength(120);
        RuleFor(c => c.Target).IsInEnum();
        RuleFor(c => c.MinQuantity).GreaterThan(0).WithMessage("الحد الأدنى للكمية يجب أن يكون أكبر من صفر.");
        RuleFor(c => c.DiscountPercent).GreaterThan(0).LessThanOrEqualTo(50).WithMessage("نسبة الخصم بين 0 و50%.");
    }
}

internal sealed class CreateDiscountRuleHandler(ICatalogDbContext db, ICurrentUser currentUser) : ICommandHandler<CreateDiscountRuleCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateDiscountRuleCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Scope.CompanyId is not { } companyId)
        {
            return CatalogErrors.NoCompany;
        }

        if (command.ProductId is { } productId && !await db.Products.AnyAsync(p => p.Id == productId, cancellationToken))
        {
            return CatalogErrors.ProductNotFound;
        }

        var created = DiscountRule.Create(companyId, command.Name, command.Target, command.Category, command.ProductId,
            command.MinQuantity, command.DiscountPercent, command.ValidFrom, command.ValidTo);
        if (created.IsFailure)
        {
            return created.Error;
        }

        db.DiscountRules.Add(created.Value);
        await db.SaveChangesAsync(cancellationToken);
        return created.Value.Id;
    }
}

public sealed record SetDiscountRuleActiveCommand(Guid Id, bool Active) : ICommand;

internal sealed class SetDiscountRuleActiveHandler(ICatalogDbContext db) : ICommandHandler<SetDiscountRuleActiveCommand>
{
    public async Task<Result> Handle(SetDiscountRuleActiveCommand command, CancellationToken cancellationToken)
    {
        var rule = await db.DiscountRules.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (rule is null)
        {
            return Result.Failure(CatalogErrors.DiscountNotFound);
        }

        rule.SetActive(command.Active);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
