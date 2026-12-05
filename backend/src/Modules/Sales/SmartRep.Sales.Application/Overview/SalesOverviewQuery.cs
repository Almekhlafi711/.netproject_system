using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Receipts;
using SmartRep.Sales.Domain.Returns;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Overview;

public sealed record DayPoint(DateOnly Date, decimal Sales, decimal Collected, int Invoices);

public sealed record RankRow(Guid Id, string Name, decimal Sales, [property: CostData] decimal Margin, int Count, decimal Quantity);

public sealed record CategoryShare(string Category, decimal Sales, [property: CostData] decimal Margin);

/// <summary>
/// لوحة المبيعات (على طريقة لوحات Salesforce و SAP): المبيعات والهامش والتحصيل للفترة مقارنة بالفترة السابقة،
/// والذمم والمتأخرات، والمعلّق للاعتماد، والسلسلة اليومية، وترتيب المناديب والأصناف والعملاء.
/// </summary>
public sealed record SalesOverview(
    DateOnly From, DateOnly To, decimal Sales, decimal PreviousSales, int Invoices, decimal AverageInvoice, decimal CashSales, decimal CreditSales,
    decimal Collected, decimal Returns, [property: CostData] decimal Margin, [property: CostData] decimal MarginPercent, decimal Receivables, decimal Overdue, int OverdueCustomers,
    int PendingInvoices, int PendingReturns, IReadOnlyList<DayPoint> Daily, IReadOnlyList<RankRow> TopReps, IReadOnlyList<RankRow> TopProducts,
    IReadOnlyList<RankRow> TopCustomers, IReadOnlyList<CategoryShare> Categories);

public sealed record GetSalesOverviewQuery(DateOnly? From, DateOnly? To) : IQuery<SalesOverview>;

internal sealed class GetSalesOverviewHandler(ISalesDbContext db, SalesClock clock) : IQueryHandler<GetSalesOverviewQuery, SalesOverview>
{
    public async Task<Result<SalesOverview>> Handle(GetSalesOverviewQuery query, CancellationToken cancellationToken)
    {
        var today = clock.Today;
        var to = query.To ?? today;
        var from = query.From ?? to.AddDays(-29);
        if (from > to)
        {
            (from, to) = (to, from);
        }

        var days = to.DayNumber - from.DayNumber + 1;
        var prevFrom = from.AddDays(-days);

        var posted = db.Invoices.AsNoTracking().Where(i => i.Status == InvoiceStatus.Posted);
        var period = posted.Where(i => i.InvoiceDate >= from && i.InvoiceDate <= to);

        var invoices = await period
            .Select(i => new { i.InvoiceDate, i.Total, i.NetAmount, i.CostAmount, i.PaymentType, i.RepId, i.RepName, i.CustomerId, i.CustomerName })
            .ToListAsync(cancellationToken);
        var previous = await posted.Where(i => i.InvoiceDate >= prevFrom && i.InvoiceDate < from).SumAsync(i => (decimal?)i.Total, cancellationToken) ?? 0;
        var receipts = await db.Receipts.AsNoTracking().Where(r => r.ReceiptDate >= from && r.ReceiptDate <= to)
            .Select(r => new { r.ReceiptDate, r.Amount }).ToListAsync(cancellationToken);
        var returns = await db.Returns.AsNoTracking().Where(r => r.Status == ReturnStatus.Posted && r.DecidedAtUtc >= SalesClock.StartUtc(from) && r.DecidedAtUtc < SalesClock.StartUtc(to.AddDays(1)))
            .SumAsync(r => (decimal?)r.Total, cancellationToken) ?? 0;
        var lines = await db.InvoiceLines.AsNoTracking()
            .Join(period, l => l.InvoiceId, i => i.Id, (l, i) => new { l.ProductId, l.ProductName, l.Category, l.Quantity, l.LineTotal, l.NetAmount, l.CostAmount })
            .ToListAsync(cancellationToken);

        var open = await posted.Where(i => i.Balance > 0).Select(i => new { i.CustomerId, i.Balance, i.DueDate }).ToListAsync(cancellationToken);
        var pendingInvoices = await db.Invoices.CountAsync(i => i.Status == InvoiceStatus.PendingApproval, cancellationToken);
        var pendingReturns = await db.Returns.CountAsync(r => r.Status == ReturnStatus.PendingApproval, cancellationToken);

        var sales = invoices.Sum(i => i.Total);
        var net = invoices.Sum(i => i.NetAmount);
        var margin = net - invoices.Sum(i => i.CostAmount);

        var daily = Enumerable.Range(0, days).Select(d => from.AddDays(d)).Select(d => new DayPoint(
            d, invoices.Where(i => i.InvoiceDate == d).Sum(i => i.Total), receipts.Where(r => r.ReceiptDate == d).Sum(r => r.Amount),
            invoices.Count(i => i.InvoiceDate == d))).ToList();

        var reps = invoices.GroupBy(i => i.RepId)
            .Select(g => new RankRow(g.Key, g.First().RepName, g.Sum(i => i.Total), g.Sum(i => i.NetAmount - i.CostAmount), g.Count(), 0))
            .OrderByDescending(r => r.Sales).ToList();
        var products = lines.GroupBy(l => l.ProductId)
            .Select(g => new RankRow(g.Key, g.First().ProductName, g.Sum(l => l.LineTotal), g.Sum(l => l.NetAmount - l.CostAmount), g.Count(), g.Sum(l => l.Quantity)))
            .OrderByDescending(r => r.Sales).Take(8).ToList();
        var customers = invoices.GroupBy(i => i.CustomerId)
            .Select(g => new RankRow(g.Key, g.First().CustomerName, g.Sum(i => i.Total), g.Sum(i => i.NetAmount - i.CostAmount), g.Count(), 0))
            .OrderByDescending(r => r.Sales).Take(8).ToList();
        var categories = lines.GroupBy(l => l.Category)
            .Select(g => new CategoryShare(g.Key, g.Sum(l => l.LineTotal), g.Sum(l => l.NetAmount - l.CostAmount)))
            .OrderByDescending(c => c.Sales).ToList();

        return new SalesOverview(
            from, to, sales, previous, invoices.Count, invoices.Count == 0 ? 0 : Math.Round(sales / invoices.Count, 0),
            invoices.Where(i => i.PaymentType == PaymentType.Cash).Sum(i => i.Total), invoices.Where(i => i.PaymentType == PaymentType.Credit).Sum(i => i.Total),
            receipts.Sum(r => r.Amount), returns, margin, net == 0 ? 0 : Math.Round(margin / net * 100, 1),
            open.Sum(i => i.Balance), open.Where(i => i.DueDate < today).Sum(i => i.Balance), open.Where(i => i.DueDate < today).Select(i => i.CustomerId).Distinct().Count(),
            pendingInvoices, pendingReturns, daily, reps, products, customers, categories);
    }
}
