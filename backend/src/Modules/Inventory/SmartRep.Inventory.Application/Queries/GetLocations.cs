using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

// مواقع المخزون (المستودعات والسيارات) برصيدها وقيمته بالتكلفة المعيارية الحالية من دليل المنتجات.

public sealed record LocationSummary(
    Guid Id, string Code, string Name, LocationKind Kind, Guid? RepId, string? RepName, string? PlateNumber, bool IsActive,
    int Skus, decimal Units, [property: CostData] decimal Value);

internal static class Costs
{
    public static async Task<Dictionary<Guid, DirectoryProduct>> ProductsAsync(ICatalogDirectory catalog, IEnumerable<Guid> ids, CancellationToken ct) =>
        (await catalog.GetProductsAsync(ids.Distinct().ToList(), ct)).ToDictionary(p => p.Id);
}

public sealed record GetLocationsQuery : IQuery<IReadOnlyList<LocationSummary>>;

internal sealed class GetLocationsHandler(IInventoryDbContext db, ICatalogDirectory catalog) : IQueryHandler<GetLocationsQuery, IReadOnlyList<LocationSummary>>
{
    public async Task<Result<IReadOnlyList<LocationSummary>>> Handle(GetLocationsQuery query, CancellationToken cancellationToken) =>
        Result.Success(await LocationSummaries.LoadAsync(db, catalog, cancellationToken));
}

internal static class LocationSummaries
{
    public static async Task<IReadOnlyList<LocationSummary>> LoadAsync(IInventoryDbContext db, ICatalogDirectory catalog, CancellationToken ct)
    {
        // موقع «فروق التحويل» ليس مستودعاً ولا سيارة: لا يُختار في تحويل ولا جرد، وحركاته تظهر في حالة الفرق
        var locations = await db.Locations.AsNoTracking().Where(l => l.Kind != LocationKind.Variance).OrderBy(l => l.Kind).ThenBy(l => l.Code).ToListAsync(ct);
        var ids = locations.Select(l => l.Id).ToList();
        var balances = await db.Balances.AsNoTracking().Where(b => ids.Contains(b.LocationId) && b.Quantity != 0).ToListAsync(ct);
        var costs = await Costs.ProductsAsync(catalog, balances.Select(b => b.ProductId), ct);

        return locations.Select(l =>
        {
            var own = balances.Where(b => b.LocationId == l.Id).ToList();
            return new LocationSummary(l.Id, l.Code, l.Name, l.Kind, l.RepId, l.RepName, l.PlateNumber, l.IsActive,
                own.Count(b => b.Quantity > 0), own.Sum(b => b.Quantity),
                Math.Round(own.Sum(b => b.Quantity * (costs.TryGetValue(b.ProductId, out var p) ? p.StandardCost : 0)), 0));
        }).ToList();
    }
}
