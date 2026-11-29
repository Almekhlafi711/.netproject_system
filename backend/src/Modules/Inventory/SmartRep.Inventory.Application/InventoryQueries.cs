using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

// ============================================================================
// استعلامات المخزون: لوحة المخزون، الأرصدة بالقيمة، دفتر الحركات، والمستندات.
// القيمة = الكمية × التكلفة المعيارية الحالية من دليل المنتجات.
// ============================================================================

public sealed record LocationSummary(
    Guid Id, string Code, string Name, LocationKind Kind, Guid? RepId, string? RepName, string? PlateNumber, bool IsActive,
    int Skus, decimal Units, decimal Value);

public sealed record BalanceRow(
    Guid LocationId, string LocationName, LocationKind LocationKind, Guid ProductId, string ProductCode, string ProductName, string Category, string Unit,
    decimal Quantity, decimal UnitCost, decimal Value, DateTime UpdatedAtUtc);

public sealed record MovementRow(
    Guid Id, DateTime OccurredAtUtc, Guid LocationId, string LocationName, string ProductCode, string ProductName, MovementType Type,
    decimal Quantity, decimal BalanceAfter, decimal UnitCost, string DocumentKind, Guid DocumentId, string DocumentNumber, string ByName);

public sealed record DocLine(Guid ProductId, string ProductCode, string ProductName, decimal Quantity, decimal? Received, decimal UnitCost, decimal? SystemQuantity, decimal? Difference);

public sealed record TransferResponse(
    Guid Id, string Number, TransferKind Kind, TransferStatus Status, Guid FromLocationId, string FromName, Guid ToLocationId, string ToName,
    string DispatchedByName, DateTime DispatchedAtUtc, string? ReceivedByName, DateTime? ReceivedAtUtc, string? ReceiveNote,
    string? SettledByName, decimal Value, decimal Variance, string? Notes, bool CanReceive, bool CanSettle, IReadOnlyList<DocLine> Lines);

public sealed record RequestResponse(
    Guid Id, string Number, RequestStatus Status, Guid RepId, string RepName, string VanName, Guid WarehouseId, string WarehouseName, DateOnly NeededFor,
    DateTime CreatedAtUtc, string? Notes, string? RejectReason, string? HandledByName, DateTime? HandledAtUtc, Guid? TransferId, decimal Value,
    IReadOnlyList<DocLine> Lines);

public sealed record CountResponse(
    Guid Id, string Number, CountStatus Status, Guid LocationId, string LocationName, string CountedByName, DateTime CountedAtUtc,
    string? ReviewedByName, DateTime? ReviewedAtUtc, string? ReviewNote, string? Notes, int Differences, decimal VarianceValue, bool CanReview,
    IReadOnlyList<DocLine> Lines);

public sealed record LowStock(Guid LocationId, string LocationName, string ProductName, decimal Quantity);

public sealed record InventoryOverview(
    decimal TotalValue, decimal WarehouseValue, decimal VanValue, int InTransit, decimal InTransitValue, int PendingRequests, int PendingCounts,
    int PendingVariances, int MovementsToday, IReadOnlyList<LocationSummary> Locations, IReadOnlyList<LowStock> LowStock);

internal static class Costs
{
    public static async Task<Dictionary<Guid, DirectoryProduct>> ProductsAsync(ICatalogDirectory catalog, IEnumerable<Guid> ids, CancellationToken ct) =>
        (await catalog.GetProductsAsync(ids.Distinct().ToList(), ct)).ToDictionary(p => p.Id);
}

// ---------------------------------------------------------------------------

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
        var locations = await db.Locations.AsNoTracking().OrderBy(l => l.Kind).ThenBy(l => l.Code).ToListAsync(ct);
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

public sealed record GetMovementsQuery(PageRequest Page, Guid? LocationId, Guid? ProductId, MovementType? Type, DateOnly? From, DateOnly? To) : IQuery<PagedResult<MovementRow>>;

internal sealed class GetMovementsHandler(IInventoryDbContext db) : IQueryHandler<GetMovementsQuery, PagedResult<MovementRow>>
{
    public async Task<Result<PagedResult<MovementRow>>> Handle(GetMovementsQuery query, CancellationToken cancellationToken)
    {
        var rows = from m in db.Movements.AsNoTracking()
                   join l in db.Locations.AsNoTracking() on m.LocationId equals l.Id
                   select new { m, l.Name };
        if (query.LocationId is { } loc)
        {
            rows = rows.Where(r => r.m.LocationId == loc);
        }

        if (query.ProductId is { } product)
        {
            rows = rows.Where(r => r.m.ProductId == product);
        }

        if (query.Type is { } type)
        {
            rows = rows.Where(r => r.m.Type == type);
        }

        if (query.From is { } from)
        {
            var start = from.ToDateTime(TimeOnly.MinValue).AddHours(-3);
            rows = rows.Where(r => r.m.OccurredAtUtc >= start);
        }

        if (query.To is { } to)
        {
            var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
            rows = rows.Where(r => r.m.OccurredAtUtc < end);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            rows = rows.Where(r => r.m.ProductName.Contains(term) || r.m.DocumentNumber.Contains(term) || r.m.ProductCode.Contains(term));
        }

        var total = await rows.CountAsync(cancellationToken);
        var items = await rows.OrderByDescending(r => r.m.OccurredAtUtc).Skip(query.Page.Skip).Take(query.Page.SafePageSize)
            .Select(r => new MovementRow(r.m.Id, r.m.OccurredAtUtc, r.m.LocationId, r.Name, r.m.ProductCode, r.m.ProductName, r.m.Type,
                r.m.Quantity, r.m.BalanceAfter, r.m.UnitCost, r.m.DocumentKind, r.m.DocumentId, r.m.DocumentNumber, r.m.ByName))
            .ToListAsync(cancellationToken);
        return new PagedResult<MovementRow>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}

// ---------------------------------------------------------------------------

public sealed record GetTransfersQuery(TransferStatus? Status) : IQuery<IReadOnlyList<TransferResponse>>;

internal sealed class GetTransfersHandler(IInventoryDbContext db, ICurrentUser user) : IQueryHandler<GetTransfersQuery, IReadOnlyList<TransferResponse>>
{
    public async Task<Result<IReadOnlyList<TransferResponse>>> Handle(GetTransfersQuery query, CancellationToken cancellationToken)
    {
        var transfers = db.Transfers.AsNoTracking().Include(t => t.Lines).AsQueryable();
        if (query.Status is { } status)
        {
            transfers = transfers.Where(t => t.Status == status);
        }

        var rows = await transfers.OrderBy(t => t.Status).ThenByDescending(t => t.DispatchedAtUtc).Take(200).ToListAsync(cancellationToken);
        var vans = await db.Locations.IgnoreQueryFilters().AsNoTracking()
            .Where(l => l.Kind == LocationKind.Van).Select(l => new { l.Id, l.RepId }).ToDictionaryAsync(l => l.Id, l => l.RepId, cancellationToken);
        var nonRep = user.Scope.Level is ScopeLevel.Warehouse or ScopeLevel.Branch or ScopeLevel.Company;
        var canSettle = user.HasPermission(Permissions.Inventory.AdjustmentApprove);

        return rows.Select(t => new TransferResponse(
            t.Id, t.Number, t.Kind, t.Status, t.FromLocationId, t.FromName, t.ToLocationId, t.ToName, t.DispatchedByName, t.DispatchedAtUtc,
            t.ReceivedByName, t.ReceivedAtUtc, t.ReceiveNote, t.SettledByName,
            Math.Round(t.Lines.Sum(l => l.Dispatched * l.UnitCost), 0), t.VarianceQuantity, t.Notes,
            t.Status == TransferStatus.InTransit && user.HasPermission(Permissions.Inventory.ReceiptConfirm)
                && (vans.TryGetValue(t.ToLocationId, out var rep) ? rep == user.UserId : nonRep),
            t.Status == TransferStatus.PendingVariance && canSettle && t.ReceivedById != user.UserId && t.DispatchedById != user.UserId,
            t.Lines.Select(l => new DocLine(l.ProductId, l.ProductCode, l.ProductName, l.Dispatched, l.Received, l.UnitCost, null, null)).ToList()))
            .ToList();
    }
}

public sealed record GetRequestsQuery(RequestStatus? Status) : IQuery<IReadOnlyList<RequestResponse>>;

internal sealed class GetRequestsHandler(IInventoryDbContext db) : IQueryHandler<GetRequestsQuery, IReadOnlyList<RequestResponse>>
{
    public async Task<Result<IReadOnlyList<RequestResponse>>> Handle(GetRequestsQuery query, CancellationToken cancellationToken)
    {
        var requests = db.Requests.AsNoTracking().Include(r => r.Lines).AsQueryable();
        if (query.Status is { } status)
        {
            requests = requests.Where(r => r.Status == status);
        }

        var rows = await requests.OrderBy(r => r.Status).ThenByDescending(r => r.CreatedAtUtc).Take(200).ToListAsync(cancellationToken);
        return rows.Select(r => new RequestResponse(
            r.Id, r.Number, r.Status, r.RepId, r.RepName, r.VanName, r.WarehouseId, r.WarehouseName, r.NeededFor, r.CreatedAtUtc, r.Notes, r.RejectReason,
            r.HandledByName, r.HandledAtUtc, r.TransferId, Math.Round(r.Lines.Sum(l => l.Quantity * l.UnitCost), 0),
            r.Lines.Select(l => new DocLine(l.ProductId, l.ProductCode, l.ProductName, l.Quantity, null, l.UnitCost, null, null)).ToList()))
            .ToList();
    }
}

public sealed record GetCountsQuery(CountStatus? Status) : IQuery<IReadOnlyList<CountResponse>>;

internal sealed class GetCountsHandler(IInventoryDbContext db, ICurrentUser user) : IQueryHandler<GetCountsQuery, IReadOnlyList<CountResponse>>
{
    public async Task<Result<IReadOnlyList<CountResponse>>> Handle(GetCountsQuery query, CancellationToken cancellationToken)
    {
        var counts = db.Counts.AsNoTracking().Include(c => c.Lines).AsQueryable();
        if (query.Status is { } status)
        {
            counts = counts.Where(c => c.Status == status);
        }

        var rows = await counts.OrderBy(c => c.Status).ThenByDescending(c => c.CountedAtUtc).Take(100).ToListAsync(cancellationToken);
        var reviewer = user.HasPermission(Permissions.Inventory.AdjustmentApprove);

        // العدّ أعمى: رصيد النظام والفروق لا تُعرض للعادّ قبل المراجعة، وتظهر للمراجع دائماً
        return rows.Select(c =>
        {
            var reveal = reviewer || c.Status != CountStatus.Submitted;
            return new CountResponse(
                c.Id, c.Number, c.Status, c.LocationId, c.LocationName, c.CountedByName, c.CountedAtUtc, c.ReviewedByName, c.ReviewedAtUtc, c.ReviewNote, c.Notes,
                reveal ? c.Lines.Count(l => l.Difference != 0) : 0,
                reveal ? Math.Round(c.Lines.Sum(l => l.Difference * l.UnitCost), 0) : 0,
                reviewer && c.Status == CountStatus.Submitted && c.CountedById != user.UserId && c.RepId != user.UserId,
                c.Lines.OrderBy(l => l.ProductName).Select(l => new DocLine(
                    l.ProductId, l.ProductCode, l.ProductName, l.CountedQuantity, null, l.UnitCost,
                    reveal ? l.SystemQuantity : null, reveal ? l.Difference : null)).ToList());
        }).ToList();
    }
}

/// <summary>سيارة المندوب: رصيدها بالقيمة، وما في الطريق إليها بانتظار تأكيد استلامه.</summary>
public sealed record MyVan(LocationSummary? Van, IReadOnlyList<BalanceRow> Stock, IReadOnlyList<TransferResponse> Incoming);

public sealed record GetMyVanQuery : IQuery<MyVan>;

internal sealed class GetMyVanHandler(
    IInventoryDbContext db, ICurrentUser user, IQueryHandler<GetBalancesQuery, IReadOnlyList<BalanceRow>> balances,
    IQueryHandler<GetTransfersQuery, IReadOnlyList<TransferResponse>> transfers, ICatalogDirectory catalog)
    : IQueryHandler<GetMyVanQuery, MyVan>
{
    public async Task<Result<MyVan>> Handle(GetMyVanQuery query, CancellationToken cancellationToken)
    {
        var van = await db.Locations.AsNoTracking().FirstOrDefaultAsync(l => l.Kind == LocationKind.Van && l.RepId == user.UserId, cancellationToken);
        if (van is null)
        {
            return new MyVan(null, [], []);
        }

        var summary = (await LocationSummaries.LoadAsync(db, catalog, cancellationToken)).FirstOrDefault(l => l.Id == van.Id);
        var stock = await balances.Handle(new GetBalancesQuery(van.Id, false), cancellationToken);
        var incoming = await transfers.Handle(new GetTransfersQuery(TransferStatus.InTransit), cancellationToken);
        return new MyVan(summary, stock.Value, incoming.Value.Where(t => t.ToLocationId == van.Id).ToList());
    }
}
