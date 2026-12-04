using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Catalog.Application.Abstractions;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Catalog.Application.Products;

/// <summary>مؤشرات الأصناف؛ متوسط الهامش وعدد ضعيفة الربحية لمن يرى التكلفة فقط.</summary>
public sealed record ProductStats(int Total, int Active, int Categories, decimal? AverageMargin, int? LowMargin);

public sealed record GetProductStatsQuery : IQuery<ProductStats>;

internal sealed class GetProductStatsHandler(ICatalogDbContext db, ICurrentUser currentUser) : IQueryHandler<GetProductStatsQuery, ProductStats>
{
    public async Task<Result<ProductStats>> Handle(GetProductStatsQuery query, CancellationToken cancellationToken)
    {
        var products = await db.Products.AsNoTracking()
            .Select(p => new { p.Id, p.Category, p.IsActive, p.StandardCost })
            .ToListAsync(cancellationToken);
        var total = products.Count;
        var active = products.Count(p => p.IsActive);
        var categories = products.Select(p => p.Category).Distinct().Count();
        if (!currentUser.CanSeeCost())
        {
            return new ProductStats(total, active, categories, null, null);
        }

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
            total, active, categories, margins.Count > 0 ? Math.Round(margins.Average(), 1) : null, margins.Count(m => m < Margin.LowThreshold));
    }
}
