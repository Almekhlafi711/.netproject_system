using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain.Orders;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

public sealed record PartnerRow(
    Guid Id, string Code, string Name, string Kind, Guid? TerritoryId, string? TerritoryName, decimal TradeDiscountPercent, int TermDays, decimal CreditLimit,
    int Orders, decimal Purchases, decimal Returns, decimal Collected, decimal Balance, decimal Overdue, decimal CreditUsed, DateOnly? LastOrder, bool IsActive);

public sealed record ChannelDay(DateOnly Date, decimal Purchases, decimal Collected);

public sealed record DistributionOverview(
    DateOnly From, DateOnly To, decimal Purchases, decimal TradeDiscount, decimal Returns, decimal Collected, decimal Balance, decimal Overdue,
    int PendingOrders, decimal ShippingCost, decimal PromotionCost, IReadOnlyList<PartnerRow> Partners, IReadOnlyList<ChannelDay> Daily);

public sealed record GetDistributionOverviewQuery(DateOnly? From, DateOnly? To) : IQuery<DistributionOverview>;

internal sealed class GetDistributionOverviewHandler(IDistributionDbContext db, ICustomerDirectory customers, IOrganizationDirectory organization, DistributionClock clock)
    : IQueryHandler<GetDistributionOverviewQuery, DistributionOverview>
{
    public async Task<Result<DistributionOverview>> Handle(GetDistributionOverviewQuery query, CancellationToken cancellationToken)
    {
        var to = query.To ?? clock.Today;
        var from = query.From ?? to.AddDays(-29);
        var today = clock.Today;

        var partners = await customers.GetPartnersAsync(null, cancellationToken);
        var posted = db.Orders.AsNoTracking().Where(o => o.Status == PartnerOrderStatus.Posted);
        var inPeriod = await posted.Where(o => o.OrderDate >= from && o.OrderDate <= to)
            .Select(o => new { o.PartnerId, o.OrderDate, o.Net, o.TradeDiscount, o.Total })
            .ToListAsync(cancellationToken);
        var open = await posted.Where(o => o.Balance != 0)
            .Select(o => new { o.PartnerId, o.Balance, o.DueDate })
            .ToListAsync(cancellationToken);
        var last = await posted.GroupBy(o => o.PartnerId).Select(g => new { g.Key, Last = g.Max(o => o.OrderDate) }).ToListAsync(cancellationToken);
        var receipts = await db.Receipts.AsNoTracking().Where(r => r.ReceiptDate >= from && r.ReceiptDate <= to)
            .Select(r => new { r.PartnerId, r.ReceiptDate, r.Amount }).ToListAsync(cancellationToken);
        var returns = await db.Returns.AsNoTracking().Where(r => r.ReturnDate >= from && r.ReturnDate <= to)
            .Select(r => new { r.PartnerId, r.Total }).ToListAsync(cancellationToken);
        var shipping = await db.Shipments.AsNoTracking().Where(s => s.ShipDate >= from && s.ShipDate <= to).SumAsync(s => (decimal?)s.Cost, cancellationToken) ?? 0;
        var promotion = await db.Campaigns.AsNoTracking().Where(c => c.StartDate <= to && c.EndDate >= from).SumAsync(c => (decimal?)c.Cost, cancellationToken) ?? 0;
        var pending = await db.Orders.AsNoTracking().CountAsync(o => o.Status == PartnerOrderStatus.PendingApproval, cancellationToken);

        var territories = await organization.GetNamesAsync(partners.Where(p => p.TerritoryId != null).Select(p => p.TerritoryId!.Value).Distinct().ToList(), cancellationToken);
        var rows = partners.Select(p =>
        {
            var mine = inPeriod.Where(o => o.PartnerId == p.Id).ToList();
            var balance = open.Where(o => o.PartnerId == p.Id).Sum(o => o.Balance);
            return new PartnerRow(
                p.Id, p.Code, p.Name, p.Kind, p.TerritoryId, p.TerritoryId is { } t ? territories.GetValueOrDefault(t) : null, p.TradeDiscountPercent, p.PaymentTermDays, p.CreditLimit,
                mine.Count, mine.Sum(o => o.Net), returns.Where(r => r.PartnerId == p.Id).Sum(r => r.Total), receipts.Where(r => r.PartnerId == p.Id).Sum(r => r.Amount),
                balance, open.Where(o => o.PartnerId == p.Id && o.DueDate < today && o.Balance > 0).Sum(o => o.Balance),
                p.CreditLimit > 0 ? Math.Round(balance / p.CreditLimit * 100, 1) : 0, last.FirstOrDefault(l => l.Key == p.Id)?.Last, p.IsActive);
        }).OrderByDescending(r => r.Purchases).ToList();

        var days = to.DayNumber - from.DayNumber + 1;
        var daily = Enumerable.Range(0, days).Select(i =>
        {
            var d = from.AddDays(i);
            return new ChannelDay(d, inPeriod.Where(o => o.OrderDate == d).Sum(o => o.Net), receipts.Where(r => r.ReceiptDate == d).Sum(r => r.Amount));
        }).ToList();

        return new DistributionOverview(
            from, to, inPeriod.Sum(o => o.Net), inPeriod.Sum(o => o.TradeDiscount), returns.Sum(r => r.Total), receipts.Sum(r => r.Amount),
            open.Sum(o => o.Balance), open.Where(o => o.DueDate < today && o.Balance > 0).Sum(o => o.Balance), pending, shipping, promotion, rows, daily);
    }
}
