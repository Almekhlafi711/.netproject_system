using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain;
using SmartRep.Distribution.Domain.Orders;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

// ============================================================================
// قراءات القناة: لوحة الشركاء، المستندات، كشف حساب الشريك وأعمار دينه، وكتالوج الطلبية برصيد المستودع.
// ============================================================================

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

// ---------------------------------------------------------------------------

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

public sealed record OrderLineView(
    Guid ProductId, string Code, string Name, string Category, string Unit, decimal Quantity, decimal ListPrice, decimal Gross, decimal TradeDiscount,
    decimal Net, decimal TaxRate, decimal Tax, decimal LineTotal, decimal ReturnedQuantity);

public sealed record DocLink(Guid Id, string Number, DateOnly Date, decimal Amount, string Kind, string? Detail);

public sealed record OrderDetail(
    Guid Id, string? Number, Guid PartnerId, string PartnerCode, string PartnerName, string PartnerKind, DateOnly OrderDate, DateOnly DueDate, int TermDays,
    decimal TradeDiscountPercent, string Status, decimal Gross, decimal TradeDiscount, decimal Net, decimal Tax, decimal Total, decimal Paid, decimal Returned,
    decimal Balance, decimal Exposure, string RecordedByName, string? DecidedByName, string? DecisionNote, string? Notes, DateTime? PostedAtUtc,
    IReadOnlyList<OrderLineView> Lines, IReadOnlyList<DocLink> Receipts, IReadOnlyList<DocLink> Returns, IReadOnlyList<DocLink> Shipments,
    decimal? ExpectedNetProfit = null);

public sealed record GetPartnerOrderQuery(Guid Id) : IQuery<OrderDetail>;

/// <summary>أسماء طرق الدفع بالعربية للعرض.</summary>
public static class PaymentMethods
{
    public static string Name(string? method) => method switch
    {
        "Cash" => "نقداً",
        "Cheque" => "شيك",
        "BankTransfer" => "حوالة بنكية",
        _ => method ?? string.Empty,
    };
}

internal sealed class GetPartnerOrderHandler(IDistributionDbContext db) : IQueryHandler<GetPartnerOrderQuery, OrderDetail>
{
    public async Task<Result<OrderDetail>> Handle(GetPartnerOrderQuery query, CancellationToken cancellationToken)
    {
        var o = await db.Orders.AsNoTracking().Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == query.Id, cancellationToken);
        if (o is null)
        {
            return DistributionErrors.OrderNotFound;
        }

        var receipts = await (from a in db.Allocations.AsNoTracking()
                              join r in db.Receipts.AsNoTracking() on a.ReceiptId equals r.Id
                              where a.OrderId == o.Id
                              select new DocLink(r.Id, r.Number, r.ReceiptDate, a.Amount, "Receipt", r.Method)).ToListAsync(cancellationToken);
        receipts = receipts.Select(r => r with { Detail = PaymentMethods.Name(r.Detail) }).ToList();
        var returns = await db.Returns.AsNoTracking().Where(r => r.OrderId == o.Id)
            .Select(r => new DocLink(r.Id, r.Number, r.ReturnDate, r.Total, "Return", r.Reason)).ToListAsync(cancellationToken);
        var id = o.Id.ToString();
        var shipments = await db.Shipments.AsNoTracking().Where(s => s.OrderIds.Contains(id))
            .Select(s => new DocLink(s.Id, s.Number, s.ShipDate, s.Cost, "Shipment", s.Carrier)).ToListAsync(cancellationToken);

        return new OrderDetail(
            o.Id, o.Number, o.PartnerId, o.PartnerCode, o.PartnerName, o.PartnerKind, o.OrderDate, o.DueDate, o.TermDays, o.TradeDiscountPercent, o.Status.ToString(),
            o.Gross, o.TradeDiscount, o.Net, o.Tax, o.Total, o.Paid, o.Returned, o.Balance, o.ExposureAtCreation, o.RecordedByName, o.DecidedByName, o.DecisionNote,
            o.Notes, o.PostedAtUtc,
            o.Lines.OrderBy(l => l.ProductCode).Select(l => new OrderLineView(
                l.ProductId, l.ProductCode, l.ProductName, l.Category, l.Unit, l.Quantity, l.ListPrice, l.Gross, l.TradeDiscount, l.Net, l.TaxRate, l.Tax,
                l.LineTotal, l.ReturnedQuantity)).ToList(),
            receipts, returns, shipments, o.ExpectedNetProfit);
    }
}

// ---------------------------------------------------------------------------

public sealed record PartnerReceiptRow(Guid Id, string Number, Guid PartnerId, string PartnerName, DateOnly Date, decimal Amount, string Method, string? Reference, string Orders, string RecordedByName);

public sealed record PartnerReturnRow(Guid Id, string Number, Guid PartnerId, string PartnerName, Guid OrderId, string OrderNumber, DateOnly Date, decimal Total, string Reason, int Lines, int SoundLines);

public sealed record ShipmentRow(Guid Id, string Number, Guid PartnerId, string PartnerName, DateOnly Date, string Carrier, decimal Cost, string OrderNumbers, string? Notes);

public sealed record CampaignRow(Guid Id, string Number, Guid PartnerId, string PartnerName, string Name, DateOnly Start, DateOnly End, int Days, decimal Cost, string? Description, string State);

public sealed record ChannelDocuments(IReadOnlyList<PartnerReceiptRow> Receipts, IReadOnlyList<PartnerReturnRow> Returns, IReadOnlyList<ShipmentRow> Shipments, IReadOnlyList<CampaignRow> Campaigns);

/// <summary>سندات القبض والمرتجعات والشحنات والحملات (آخر 300 من كل نوع، أو لشريك محدد).</summary>
public sealed record GetChannelDocumentsQuery(Guid? PartnerId) : IQuery<ChannelDocuments>;

internal sealed class GetChannelDocumentsHandler(IDistributionDbContext db, DistributionClock clock) : IQueryHandler<GetChannelDocumentsQuery, ChannelDocuments>
{
    public async Task<Result<ChannelDocuments>> Handle(GetChannelDocumentsQuery query, CancellationToken cancellationToken)
    {
        var pid = query.PartnerId;
        var today = clock.Today;
        var receipts = await db.Receipts.AsNoTracking().Where(r => pid == null || r.PartnerId == pid)
            .OrderByDescending(r => r.ReceiptDate).ThenByDescending(r => r.Number).Take(300)
            .Select(r => new PartnerReceiptRow(r.Id, r.Number, r.PartnerId, r.PartnerName, r.ReceiptDate, r.Amount, r.Method, r.Reference,
                string.Join("، ", r.Allocations.Select(a => a.OrderNumber)), r.RecordedByName))
            .ToListAsync(cancellationToken);
        var returns = await db.Returns.AsNoTracking().Where(r => pid == null || r.PartnerId == pid)
            .OrderByDescending(r => r.ReturnDate).ThenByDescending(r => r.Number).Take(300)
            .Select(r => new PartnerReturnRow(r.Id, r.Number, r.PartnerId, r.PartnerName, r.OrderId, r.OrderNumber, r.ReturnDate, r.Total, r.Reason, r.Lines.Count, r.Lines.Count(l => l.Sound)))
            .ToListAsync(cancellationToken);
        var shipments = await db.Shipments.AsNoTracking().Where(s => pid == null || s.PartnerId == pid)
            .OrderByDescending(s => s.ShipDate).ThenByDescending(s => s.Number).Take(300)
            .Select(s => new ShipmentRow(s.Id, s.Number, s.PartnerId, s.PartnerName, s.ShipDate, s.Carrier, s.Cost, s.OrderNumbers, s.Notes))
            .ToListAsync(cancellationToken);
        var campaigns = await db.Campaigns.AsNoTracking().Where(c => pid == null || c.PartnerId == pid)
            .OrderByDescending(c => c.StartDate).Take(300)
            .ToListAsync(cancellationToken);
        return new ChannelDocuments(receipts, returns, shipments, campaigns.Select(c => new CampaignRow(
            c.Id, c.Number, c.PartnerId, c.PartnerName, c.Name, c.StartDate, c.EndDate, c.Days, c.Cost, c.Description,
            today < c.StartDate ? "Planned" : today > c.EndDate ? "Ended" : "Active")).ToList());
    }
}

// ---------------------------------------------------------------------------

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

// ---------------------------------------------------------------------------

public sealed record CatalogItem(Guid ProductId, string Code, string Name, string Category, string Unit, decimal Price, decimal TaxRate, decimal Available);

public sealed record OrderCatalog(
    Guid PartnerId, string PartnerName, string Kind, decimal TradeDiscountPercent, int TermDays, decimal CreditLimit, decimal OpenBalance, decimal AvailableCredit,
    string? WarehouseName, IReadOnlyList<CatalogItem> Items, IReadOnlyList<IncentiveTierView> Tiers, decimal MonthQuantity);

public sealed record IncentiveTierView(decimal MinQuantity, decimal BonusPercent);

public sealed record GetOrderCatalogQuery(Guid PartnerId) : IQuery<OrderCatalog>;

/// <summary>كتالوج الطلبية: أسعار القائمة، ورصيد المستودع، وشروط الشريك وحده المتاح، وكمياته هذا الشهر مقابل شرائح حوافزه.</summary>
internal sealed class GetOrderCatalogHandler(
    IDistributionDbContext db, PartnerProfiles partners, ICatalogDirectory catalog, IWarehouseStock stock, DistributionClock clock)
    : IQueryHandler<GetOrderCatalogQuery, OrderCatalog>
{
    public async Task<Result<OrderCatalog>> Handle(GetOrderCatalogQuery query, CancellationToken cancellationToken)
    {
        var partner = await partners.GetAsync(query.PartnerId, clock.Today, false, cancellationToken);
        if (partner.IsFailure)
        {
            return partner.Error;
        }

        var p = partner.Value;
        var warehouse = await stock.GetBranchWarehouseAsync(p.BranchId, cancellationToken);
        var balances = warehouse is null ? new Dictionary<Guid, decimal>() : await stock.GetBalancesAsync(warehouse.Id, cancellationToken);
        var (_, prices) = await catalog.GetPricesAsync(null, null, clock.Today, cancellationToken);
        var open = await db.Orders.Where(o => o.PartnerId == p.Id && o.Status == PartnerOrderStatus.Posted).SumAsync(o => (decimal?)o.Balance, cancellationToken) ?? 0;
        var month = new DateOnly(clock.Today.Year, clock.Today.Month, 1);
        var monthQty = await db.OrderLines
            .Where(l => db.Orders.Any(o => o.Id == l.OrderId && o.PartnerId == p.Id && o.Status == PartnerOrderStatus.Posted && o.OrderDate >= month))
            .SumAsync(l => (decimal?)(l.Quantity - l.ReturnedQuantity), cancellationToken) ?? 0;

        return new OrderCatalog(
            p.Id, p.Name, p.Kind, p.TradeDiscountPercent, p.PaymentTermDays, p.CreditLimit, open, p.CreditLimit > 0 ? p.CreditLimit - open : 0, warehouse?.Name,
            prices.OrderBy(x => x.Category).ThenBy(x => x.Code)
                .Select(x => new CatalogItem(x.ProductId, x.Code, x.Name, x.Category, x.Unit, x.Price, x.TaxRate, balances.GetValueOrDefault(x.ProductId))).ToList(),
            p.Tiers.Select(t => new IncentiveTierView(t.MinQuantity, t.BonusPercent)).ToList(), monthQty);
    }
}
