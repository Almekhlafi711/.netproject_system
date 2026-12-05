using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain.Orders;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

public sealed record OrderRow(
    Guid Id, string? Number, Guid PartnerId, string PartnerName, string PartnerKind, DateOnly OrderDate, DateOnly DueDate, string Status,
    decimal Gross, decimal TradeDiscount, decimal Net, decimal Total, decimal Paid, decimal Returned, decimal Balance, bool Overdue, int Lines, string RecordedByName);

public sealed record GetPartnerOrdersQuery(PageRequest Page, Guid? PartnerId, string? Status, DateOnly? From, DateOnly? To) : IQuery<PagedResult<OrderRow>>;

internal sealed class GetPartnerOrdersHandler(IDistributionDbContext db, DistributionClock clock) : IQueryHandler<GetPartnerOrdersQuery, PagedResult<OrderRow>>
{
    public async Task<Result<PagedResult<OrderRow>>> Handle(GetPartnerOrdersQuery query, CancellationToken cancellationToken)
    {
        var today = clock.Today;
        var orders = db.Orders.AsNoTracking();
        if (query.PartnerId is { } pid)
        {
            orders = orders.Where(o => o.PartnerId == pid);
        }

        if (Enum.TryParse<PartnerOrderStatus>(query.Status, out var status))
        {
            orders = orders.Where(o => o.Status == status);
        }

        if (query.From is { } from)
        {
            orders = orders.Where(o => o.OrderDate >= from);
        }

        if (query.To is { } to)
        {
            orders = orders.Where(o => o.OrderDate <= to);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            orders = orders.Where(o => (o.Number != null && o.Number.Contains(term)) || o.PartnerName.Contains(term));
        }

        var total = await orders.CountAsync(cancellationToken);
        var rows = await orders
            .OrderBy(o => o.Status == PartnerOrderStatus.PendingApproval ? 0 : 1).ThenByDescending(o => o.OrderDate).ThenByDescending(o => o.Number)
            .Skip(query.Page.Skip).Take(query.Page.SafePageSize)
            .Select(o => new OrderRow(
                o.Id, o.Number, o.PartnerId, o.PartnerName, o.PartnerKind, o.OrderDate, o.DueDate, o.Status.ToString(), o.Gross, o.TradeDiscount, o.Net, o.Total,
                o.Paid, o.Returned, o.Balance, o.Status == PartnerOrderStatus.Posted && o.Balance > 0 && o.DueDate < today, o.Lines.Count, o.RecordedByName))
            .ToListAsync(cancellationToken);
        return new PagedResult<OrderRow>(rows, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}
