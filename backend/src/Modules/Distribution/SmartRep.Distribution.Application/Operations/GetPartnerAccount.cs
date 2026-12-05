using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain.Orders;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

public sealed record StatementLine(DateOnly Date, string Kind, Guid DocumentId, string Number, string Description, decimal Debit, decimal Credit, decimal Balance);

public sealed record AgingBucket(string Key, string Label, decimal Amount);

public sealed record PartnerAccount(
    Guid PartnerId, string Code, string Name, string Kind, decimal TradeDiscountPercent, int TermDays, decimal CreditLimit, decimal Balance, decimal Overdue,
    decimal Available, decimal AverageDaysToPay, IReadOnlyList<AgingBucket> Aging, IReadOnlyList<StatementLine> Statement, IReadOnlyList<OrderRow> OpenOrders,
    IReadOnlyList<string> Warnings);

public sealed record GetPartnerAccountQuery(Guid PartnerId) : IQuery<PartnerAccount>;

/// <summary>كشف حساب الشريك بالرصيد الجاري، وأعمار دينه حسب الاستحقاق، ومتوسط مدة سداده الفعلية.</summary>
internal sealed class GetPartnerAccountHandler(IDistributionDbContext db, PartnerProfiles partners, DistributionClock clock) : IQueryHandler<GetPartnerAccountQuery, PartnerAccount>
{
    public async Task<Result<PartnerAccount>> Handle(GetPartnerAccountQuery query, CancellationToken cancellationToken)
    {
        var partner = await partners.GetAsync(query.PartnerId, clock.Today, false, cancellationToken);
        if (partner.IsFailure)
        {
            return partner.Error;
        }

        var p = partner.Value;
        var today = clock.Today;
        var orders = await db.Orders.AsNoTracking().Include(o => o.Lines).Where(o => o.PartnerId == p.Id && o.Status == PartnerOrderStatus.Posted).ToListAsync(cancellationToken);
        var receipts = await db.Receipts.AsNoTracking().Include(r => r.Allocations).Where(r => r.PartnerId == p.Id).ToListAsync(cancellationToken);
        var returns = await db.Returns.AsNoTracking().Where(r => r.PartnerId == p.Id).ToListAsync(cancellationToken);

        var events = orders.Select(o => (o.OrderDate, 0, "Order", o.Id, o.Number!, $"طلبية · {o.Lines.Count} صنف · خصم تجاري {o.TradeDiscount.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture)}", o.Total, 0m))
            .Concat(receipts.Select(r => (r.ReceiptDate, 1, "Receipt", r.Id, r.Number, $"سند قبض ({PaymentMethods.Name(r.Method)}){(r.Reference is null ? "" : $" · {r.Reference}")}", 0m, r.Amount)))
            .Concat(returns.Select(r => (r.ReturnDate, 2, "Return", r.Id, r.Number, $"مرتجع على {r.OrderNumber} · {r.Reason}", 0m, r.Total)))
            .OrderBy(e => e.Item1).ThenBy(e => e.Item2).ThenBy(e => e.Item5)
            .ToList();
        decimal running = 0;
        var statement = new List<StatementLine>();
        foreach (var e in events)
        {
            running += e.Item7 - e.Item8;
            statement.Add(new StatementLine(e.Item1, e.Item3, e.Item4, e.Item5, e.Item6, e.Item7, e.Item8, running));
        }

        var open = orders.Where(o => o.Balance > 0).ToList();
        decimal Bucket(int min, int max) => open.Where(o => today.DayNumber - o.DueDate.DayNumber >= min && today.DayNumber - o.DueDate.DayNumber <= max).Sum(o => o.Balance);
        var aging = new List<AgingBucket>
        {
            new("current", "غير مستحق", open.Where(o => o.DueDate >= today).Sum(o => o.Balance)),
            new("d30", "1–30 يوماً", Bucket(1, 30)),
            new("d60", "31–60 يوماً", Bucket(31, 60)),
            new("d90", "61–90 يوماً", Bucket(61, 90)),
            new("d90p", "أكثر من 90", Bucket(91, int.MaxValue)),
        };

        // متوسط مدة السداد الفعلية مرجحاً بالمبلغ (من تاريخ الطلبية إلى تاريخ السند)
        var paid = receipts.SelectMany(r => r.Allocations.Select(a => (r.ReceiptDate, a.OrderId, a.Amount)))
            .Join(orders, a => a.OrderId, o => o.Id, (a, o) => (Days: a.ReceiptDate.DayNumber - o.OrderDate.DayNumber, a.Amount))
            .ToList();
        var avgDays = paid.Sum(x => x.Amount) == 0 ? 0 : Math.Round(paid.Sum(x => x.Days * x.Amount) / paid.Sum(x => x.Amount), 1);
        var balance = orders.Sum(o => o.Balance);
        var warnings = new List<string>();
        if (p.CreditLimit <= 0)
        {
            warnings.Add("لا حد ائتماني مسجل للشريك: كل طلبياته تُرحَّل دون فحص ائتماني.");
        }

        if (p.Tiers.Count == 0)
        {
            warnings.Add("لا شرائح حوافز مسجلة: ربحيته تُحتسب بلا حوافز كمية.");
        }

        return new PartnerAccount(
            p.Id, p.Code, p.Name, p.Kind, p.TradeDiscountPercent, p.PaymentTermDays, p.CreditLimit, balance,
            open.Where(o => o.DueDate < today).Sum(o => o.Balance), p.CreditLimit > 0 ? p.CreditLimit - balance : 0, avgDays, aging,
            statement.AsEnumerable().Reverse().ToList(),
            open.OrderBy(o => o.DueDate).Select(o => new OrderRow(
                o.Id, o.Number, o.PartnerId, o.PartnerName, o.PartnerKind, o.OrderDate, o.DueDate, o.Status.ToString(), o.Gross, o.TradeDiscount, o.Net, o.Total,
                o.Paid, o.Returned, o.Balance, o.DueDate < today, o.Lines.Count, o.RecordedByName)).ToList(),
            warnings);
    }
}
