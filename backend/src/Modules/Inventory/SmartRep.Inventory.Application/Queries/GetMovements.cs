using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

public sealed record MovementRow(
    Guid Id, DateTime OccurredAtUtc, Guid LocationId, string LocationName, string ProductCode, string ProductName, MovementType Type,
    decimal Quantity, decimal BalanceAfter, [property: CostData] decimal UnitCost, string DocumentKind, Guid DocumentId, string DocumentNumber, string ByName);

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
