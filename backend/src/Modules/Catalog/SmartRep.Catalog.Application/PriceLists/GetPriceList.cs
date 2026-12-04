using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Catalog.Application.Abstractions;
using SmartRep.Catalog.Application.Products;
using SmartRep.Catalog.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Catalog.Application.PriceLists;

/// <summary>سعر صنف في القائمة وحدّه الأدنى المحلي؛ التكلفة والهامش و«الحد دون التكلفة» لمن يرى التكلفة فقط.</summary>
public sealed record PriceListLineResponse(
    Guid ProductId, string ProductCode, string ProductName, string Category, string Unit,
    decimal? StandardCost, decimal Price, decimal MinPrice, decimal? MarginPercent, bool? BelowCost);

public sealed record PriceListDetailResponse(PriceListResponse Header, IReadOnlyList<PriceListLineResponse> Lines);

public sealed record GetPriceListQuery(Guid Id) : IQuery<PriceListDetailResponse>;

internal sealed class GetPriceListHandler(ICatalogDbContext db, ICurrentUser currentUser, TimeProvider time)
    : IQueryHandler<GetPriceListQuery, PriceListDetailResponse>
{
    public async Task<Result<PriceListDetailResponse>> Handle(GetPriceListQuery query, CancellationToken cancellationToken)
    {
        var list = await db.PriceLists.AsNoTracking().FirstOrDefaultAsync(l => l.Id == query.Id, cancellationToken);
        if (list is null)
        {
            return CatalogErrors.PriceListNotFound;
        }

        var lines = await (from l in db.PriceListLines.AsNoTracking()
                           join p in db.Products.AsNoTracking() on l.ProductId equals p.Id
                           where l.PriceListId == list.Id
                           orderby p.Category, p.Name
                           select new { l.ProductId, p.Code, p.Name, p.Category, p.Unit, p.StandardCost, l.Price, l.MinPrice })
            .ToListAsync(cancellationToken);

        var cost = currentUser.CanSeeCost();
        var items = lines.Select(l => new PriceListLineResponse(
            l.ProductId, l.Code, l.Name, l.Category, l.Unit, cost ? l.StandardCost : null, l.Price, l.MinPrice,
            cost ? Margin.Of(l.Price, l.StandardCost) : null, cost ? l.MinPrice < l.StandardCost : null)).ToList();

        var margins = items.Where(i => i.MarginPercent.HasValue).Select(i => i.MarginPercent!.Value).ToList();
        var header = new PriceListResponse(
            list.Id, list.Code, list.Name, list.Currency, list.ValidFrom, list.ValidTo, list.IsDefault, list.IsActive,
            list.IsValidOn(Today.Of(time)), items.Count, margins.Count > 0 ? Math.Round(margins.Average(), 1) : null,
            list.SourceSystem, list.SyncedAtUtc);

        return new PriceListDetailResponse(header, items);
    }
}
