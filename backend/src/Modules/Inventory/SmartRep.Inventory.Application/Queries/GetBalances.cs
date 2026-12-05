using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

public sealed record BalanceRow(
    Guid LocationId, string LocationName, LocationKind LocationKind, Guid ProductId, string ProductCode, string ProductName, string Category, string Unit,
    decimal Quantity, [property: CostData] decimal UnitCost, [property: CostData] decimal Value, DateTime UpdatedAtUtc);

public sealed record GetBalancesQuery(Guid? LocationId, bool IncludeZero) : IQuery<IReadOnlyList<BalanceRow>>;

internal sealed class GetBalancesHandler(IInventoryDbContext db, ICatalogDirectory catalog) : IQueryHandler<GetBalancesQuery, IReadOnlyList<BalanceRow>>
{
    public async Task<Result<IReadOnlyList<BalanceRow>>> Handle(GetBalancesQuery query, CancellationToken cancellationToken)
    {
        var rows = from b in db.Balances.AsNoTracking()
                   join l in db.Locations.AsNoTracking() on b.LocationId equals l.Id
                   select new { b, l.Name, l.Kind };
        if (query.LocationId is { } locationId)
        {
            rows = rows.Where(r => r.b.LocationId == locationId);
        }

        if (!query.IncludeZero)
        {
            rows = rows.Where(r => r.b.Quantity != 0);
        }

        var list = await rows.ToListAsync(cancellationToken);
        var products = await Costs.ProductsAsync(catalog, list.Select(r => r.b.ProductId), cancellationToken);
        return list
            .Where(r => products.ContainsKey(r.b.ProductId))
            .Select(r =>
            {
                var p = products[r.b.ProductId];
                return new BalanceRow(r.b.LocationId, r.Name, r.Kind, p.Id, p.Code, p.Name, p.Category, p.Unit, r.b.Quantity, p.StandardCost, Math.Round(r.b.Quantity * p.StandardCost, 0), r.b.UpdatedAtUtc);
            })
            .OrderBy(r => r.LocationKind).ThenBy(r => r.LocationName).ThenBy(r => r.Category).ThenBy(r => r.ProductName)
            .ToList();
    }
}
