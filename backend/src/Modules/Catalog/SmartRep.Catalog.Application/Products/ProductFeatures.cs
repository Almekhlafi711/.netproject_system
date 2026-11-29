using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Catalog.Application.Abstractions;
using SmartRep.Catalog.Domain;
using SmartRep.Catalog.Domain.Products;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Catalog.Application.Products;

// المنتجات (FR-04): القائمة مع سعر القائمة الافتراضية وهامش الربح المعياري لكل صنف،
// فيرى مدير المبيعات فوراً الأصناف ذات الهامش الضعيف.

public sealed record ProductResponse(
    Guid Id,
    string Code,
    string Name,
    string? Barcode,
    string Category,
    string? Brand,
    string Unit,
    int PackSize,
    decimal StandardCost,
    decimal TaxRate,
    bool IsActive,
    decimal? DefaultPrice,
    decimal? MarginPercent);

public sealed record CategorySummary(string Name, int Count);

public sealed record ProductStats(int Total, int Active, int Categories, decimal? AverageMargin, int LowMargin);

internal static class Margin
{
    /// <summary>هامش الربح من سعر البيع: (السعر − التكلفة) ÷ السعر.</summary>
    public static decimal? Of(decimal? price, decimal cost) =>
        price is > 0 ? Math.Round((price.Value - cost) / price.Value * 100, 1) : null;

    /// <summary>الهامش الذي دونه يُعلَّم الصنف «ضعيف الربحية» في الواجهة.</summary>
    public const decimal LowThreshold = 10;
}

// ---------------------------------------------------------------------------

public sealed record GetProductsQuery(PageRequest Page, string? Category, bool? Active) : IQuery<PagedResult<ProductResponse>>;

internal sealed class GetProductsHandler(ICatalogDbContext db) : IQueryHandler<GetProductsQuery, PagedResult<ProductResponse>>
{
    public async Task<Result<PagedResult<ProductResponse>>> Handle(GetProductsQuery query, CancellationToken cancellationToken)
    {
        var products = db.Products.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Category))
        {
            products = products.Where(p => p.Category == query.Category);
        }

        if (query.Active is { } active)
        {
            products = products.Where(p => p.IsActive == active);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            products = products.Where(p => p.Name.Contains(term) || p.Code.Contains(term) || (p.Barcode != null && p.Barcode == term));
        }

        // سعر القائمة الافتراضية (إن وجدت) بربط يساري داخل نفس الوحدة
        var defaultList = db.PriceLists.Where(l => l.IsDefault).Select(l => (Guid?)l.Id);
        var rows = from p in products
                   from line in db.PriceListLines.Where(l => l.ProductId == p.Id && l.PriceListId == defaultList.FirstOrDefault()).DefaultIfEmpty()
                   select new { p, Price = (decimal?)line!.Price };

        var total = await rows.CountAsync(cancellationToken);
        var items = await rows
            .OrderBy(r => r.p.Category).ThenBy(r => r.p.Name)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .ToListAsync(cancellationToken);

        var result = items.Select(r => new ProductResponse(
            r.p.Id, r.p.Code, r.p.Name, r.p.Barcode, r.p.Category, r.p.Brand, r.p.Unit, r.p.PackSize,
            r.p.StandardCost, r.p.TaxRate, r.p.IsActive, r.Price, Margin.Of(r.Price, r.p.StandardCost))).ToList();

        return new PagedResult<ProductResponse>(result, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}

public sealed record GetCategoriesQuery : IQuery<IReadOnlyList<CategorySummary>>;

internal sealed class GetCategoriesHandler(ICatalogDbContext db) : IQueryHandler<GetCategoriesQuery, IReadOnlyList<CategorySummary>>
{
    public async Task<Result<IReadOnlyList<CategorySummary>>> Handle(GetCategoriesQuery query, CancellationToken cancellationToken) =>
        await db.Products.AsNoTracking()
            .GroupBy(p => p.Category)
            .OrderBy(g => g.Key)
            .Select(g => new CategorySummary(g.Key, g.Count()))
            .ToListAsync(cancellationToken);
}

public sealed record GetProductStatsQuery : IQuery<ProductStats>;

internal sealed class GetProductStatsHandler(ICatalogDbContext db) : IQueryHandler<GetProductStatsQuery, ProductStats>
{
    public async Task<Result<ProductStats>> Handle(GetProductStatsQuery query, CancellationToken cancellationToken)
    {
        var products = await db.Products.AsNoTracking()
            .Select(p => new { p.Id, p.Category, p.IsActive, p.StandardCost })
            .ToListAsync(cancellationToken);

        var prices = await (from l in db.PriceListLines.AsNoTracking()
                            join list in db.PriceLists.AsNoTracking() on l.PriceListId equals list.Id
                            where list.IsDefault
                            select new { l.ProductId, l.Price })
            .ToDictionaryAsync(x => x.ProductId, x => x.Price, cancellationToken);

        var margins = products
            .Where(p => p.IsActive && prices.ContainsKey(p.Id))
            .Select(p => Margin.Of(prices[p.Id], p.StandardCost)!.Value)
            .ToList();

        return new ProductStats(
            products.Count,
            products.Count(p => p.IsActive),
            products.Select(p => p.Category).Distinct().Count(),
            margins.Count > 0 ? Math.Round(margins.Average(), 1) : null,
            margins.Count(m => m < Margin.LowThreshold));
    }
}

// ---------------------------------------------------------------------------

public sealed record CreateProductCommand(
    string Code, string Name, string? Barcode, string Category, string? Brand,
    string Unit, int PackSize, decimal StandardCost, decimal TaxRate) : ICommand<Guid>;

public sealed record UpdateProductCommand(
    Guid Id, string Name, string? Barcode, string Category, string? Brand,
    string Unit, int PackSize, decimal StandardCost, decimal TaxRate) : ICommand;

public sealed record SetProductActiveCommand(Guid Id, bool Active) : ICommand;

internal sealed class CreateProductValidator : AbstractValidator<CreateProductCommand>
{
    public CreateProductValidator()
    {
        RuleFor(c => c.Code).NotEmpty().WithMessage("رمز الصنف مطلوب.")
            .MaximumLength(Product.CodeMaxLength)
            .Matches("^[A-Za-z0-9-]+$").WithMessage("رمز الصنف يقبل الحروف اللاتينية والأرقام والشرطة فقط.");
        RuleFor(c => c.Name).NotEmpty().WithMessage("اسم الصنف مطلوب.").MaximumLength(200);
        RuleFor(c => c.Category).NotEmpty().WithMessage("الفئة مطلوبة.").MaximumLength(80);
        RuleFor(c => c.Unit).NotEmpty().WithMessage("وحدة البيع مطلوبة.").MaximumLength(30);
        RuleFor(c => c.PackSize).InclusiveBetween(1, 10_000).WithMessage("عدد الحبات في الوحدة بين 1 و10000.");
        RuleFor(c => c.StandardCost).GreaterThanOrEqualTo(0).WithMessage("التكلفة لا تكون سالبة.");
        RuleFor(c => c.TaxRate).InclusiveBetween(0, 100).WithMessage("نسبة الضريبة بين 0 و100.");
        RuleFor(c => c.Barcode).MaximumLength(50);
        RuleFor(c => c.Brand).MaximumLength(80);
    }
}

internal sealed class UpdateProductValidator : AbstractValidator<UpdateProductCommand>
{
    public UpdateProductValidator()
    {
        RuleFor(c => c.Name).NotEmpty().WithMessage("اسم الصنف مطلوب.").MaximumLength(200);
        RuleFor(c => c.Category).NotEmpty().WithMessage("الفئة مطلوبة.").MaximumLength(80);
        RuleFor(c => c.Unit).NotEmpty().WithMessage("وحدة البيع مطلوبة.").MaximumLength(30);
        RuleFor(c => c.PackSize).InclusiveBetween(1, 10_000).WithMessage("عدد الحبات في الوحدة بين 1 و10000.");
        RuleFor(c => c.StandardCost).GreaterThanOrEqualTo(0).WithMessage("التكلفة لا تكون سالبة.");
        RuleFor(c => c.TaxRate).InclusiveBetween(0, 100).WithMessage("نسبة الضريبة بين 0 و100.");
        RuleFor(c => c.Barcode).MaximumLength(50);
        RuleFor(c => c.Brand).MaximumLength(80);
    }
}

internal sealed class CreateProductHandler(ICatalogDbContext db, ICurrentUser currentUser) : ICommandHandler<CreateProductCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateProductCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Scope.CompanyId is not { } companyId)
        {
            return CatalogErrors.NoCompany;
        }

        var code = Product.NormalizeCode(command.Code);
        if (await db.Products.IgnoreQueryFilters([QueryFilters.SoftDelete]).AnyAsync(p => p.Code == code, cancellationToken))
        {
            return CatalogErrors.DuplicateCode(code);
        }

        var product = Product.Create(companyId, code, command.Name, command.Barcode, command.Category, command.Brand,
            command.Unit, command.PackSize, command.StandardCost, command.TaxRate);
        db.Products.Add(product);
        await db.SaveChangesAsync(cancellationToken);
        return product.Id;
    }
}

internal sealed class UpdateProductHandler(ICatalogDbContext db) : ICommandHandler<UpdateProductCommand>
{
    public async Task<Result> Handle(UpdateProductCommand command, CancellationToken cancellationToken)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (product is null)
        {
            return Result.Failure(CatalogErrors.ProductNotFound);
        }

        product.Update(command.Name, command.Barcode, command.Category, command.Brand, command.Unit, command.PackSize, command.StandardCost, command.TaxRate);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

internal sealed class SetProductActiveHandler(ICatalogDbContext db) : ICommandHandler<SetProductActiveCommand>
{
    public async Task<Result> Handle(SetProductActiveCommand command, CancellationToken cancellationToken)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (product is null)
        {
            return Result.Failure(CatalogErrors.ProductNotFound);
        }

        product.SetActive(command.Active);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
