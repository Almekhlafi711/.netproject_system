using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

public sealed record LowStock(Guid LocationId, string LocationName, string ProductName, decimal Quantity);

public sealed record InventoryOverview(
    [property: CostData] decimal TotalValue, [property: CostData] decimal WarehouseValue, [property: CostData] decimal VanValue, int InTransit,
    [property: CostData] decimal InTransitValue, int PendingRequests, int PendingCounts,
    int PendingVariances, int MovementsToday, IReadOnlyList<LocationSummary> Locations, IReadOnlyList<LowStock> LowStock);

public sealed record GetOverviewQuery : IQuery<InventoryOverview>;

internal sealed class GetOverviewHandler(IInventoryDbContext db, ICatalogDirectory catalog, TimeProvider time) : IQueryHandler<GetOverviewQuery, InventoryOverview>
{
    public async Task<Result<InventoryOverview>> Handle(GetOverviewQuery query, CancellationToken cancellationToken)
    {
        var locations = await LocationSummaries.LoadAsync(db, catalog, cancellationToken);
        var transit = await db.Transfers.AsNoTracking().Include(t => t.Lines).Where(t => t.Status == TransferStatus.InTransit).ToListAsync(cancellationToken);
        var since = time.GetUtcNow().UtcDateTime.Date;

        // الأصناف الحرجة: رصيد مستودع أقل من 20 وحدة، أو رصيد سيارة أقل من 3
        var low = await (from b in db.Balances.AsNoTracking()
                         join l in db.Locations.AsNoTracking() on b.LocationId equals l.Id
                         where (l.Kind == LocationKind.Warehouse && b.Quantity < 20) || (l.Kind == LocationKind.Van && b.Quantity > 0 && b.Quantity < 3)
                         orderby b.Quantity
                         select new { b.LocationId, l.Name, b.ProductId, b.Quantity })
            .Take(12).ToListAsync(cancellationToken);
        var names = await Costs.ProductsAsync(catalog, low.Select(x => x.ProductId), cancellationToken);

        return new InventoryOverview(
            locations.Sum(l => l.Value),
            locations.Where(l => l.Kind == LocationKind.Warehouse).Sum(l => l.Value),
            locations.Where(l => l.Kind == LocationKind.Van).Sum(l => l.Value),
            transit.Count,
            Math.Round(transit.Sum(t => t.Lines.Sum(l => l.Dispatched * l.UnitCost)), 0),
            await db.Requests.CountAsync(r => r.Status == RequestStatus.Submitted, cancellationToken),
            await db.Counts.CountAsync(c => c.Status == CountStatus.Submitted, cancellationToken),
            await db.Transfers.CountAsync(t => t.Status == TransferStatus.PendingVariance, cancellationToken),
            await db.Movements.CountAsync(m => m.OccurredAtUtc >= since, cancellationToken),
            locations,
            low.Select(x => new LowStock(x.LocationId, x.Name, names.TryGetValue(x.ProductId, out var p) ? p.Name : "—", x.Quantity)).ToList());
    }
}
