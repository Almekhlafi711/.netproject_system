using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Catalog.Application.Abstractions;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Catalog.Application.Products;

/// <summary>فئة من الـ ERP بعدد أصنافها.</summary>
public sealed record CategorySummary(string Code, string Name, bool IsActive, int Count);

public sealed record GetCategoriesQuery : IQuery<IReadOnlyList<CategorySummary>>;

/// <summary>قائمة الفئات كما في الـ ERP (D4.4)، وعدد أصناف كل منها برمزها.</summary>
internal sealed class GetCategoriesHandler(ICatalogDbContext db) : IQueryHandler<GetCategoriesQuery, IReadOnlyList<CategorySummary>>
{
    public async Task<Result<IReadOnlyList<CategorySummary>>> Handle(GetCategoriesQuery query, CancellationToken cancellationToken)
    {
        var counts = await db.Products.AsNoTracking()
            .Where(p => p.CategoryCode != null)
            .GroupBy(p => p.CategoryCode!)
            .Select(g => new { Code = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Code, g => g.Count, cancellationToken);

        var categories = await db.ProductCategories.AsNoTracking().OrderBy(c => c.Name).ToListAsync(cancellationToken);
        return categories.Select(c => new CategorySummary(c.Code, c.Name, c.IsActive, counts.GetValueOrDefault(c.Code))).ToList();
    }
}
