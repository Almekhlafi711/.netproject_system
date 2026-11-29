using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Profitability.Application.Abstractions;
using SmartRep.Profitability.Application.Costs;
using SmartRep.Profitability.Domain;
using SmartRep.Profitability.Domain.Costs;
using SmartRep.Profitability.Domain.Ledger;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Profitability.Application.Reports;

// ============================================================================
// تقارير صافي الربح الحقيقي (FR-25): سلسلة الربح من إجمالي المبيعات حتى الصافي، وتوزيعه حسب أي بُعد
// (المندوب، العميل، الصنف، الفئة، المنطقة، الفريق، الفرع)، وتفصيل كل عملية بأساس احتساب كل قيد.
// كلها تُقرأ من دفتر القيود وتمر بنطاق المستخدم (مدير المبيعات فرعه، والمشرف فريقه، والإدارة الشركة).
// ============================================================================

/// <summary>مرشح مشترك: فترة (افتراضياً آخر 30 يوماً) وأي بُعد.</summary>
public sealed record ProfitFilter(
    DateOnly? From = null,
    DateOnly? To = null,
    Guid? BranchId = null,
    Guid? TeamId = null,
    Guid? RepId = null,
    Guid? CustomerId = null,
    Guid? ProductId = null,
    Guid? TerritoryId = null,
    string? Category = null,
    string? Channel = null,
    Guid? PartnerId = null)
{
    public (DateOnly From, DateOnly To) Period(DateOnly today)
    {
        var to = To ?? today;
        var from = From ?? to.AddDays(-29);
        return from > to ? (to, from) : (from, to);
    }

    internal IQueryable<ProfitEntry> Apply(IQueryable<ProfitEntry> entries, DateOnly from, DateOnly to)
    {
        var q = entries.Where(e => e.Date >= from && e.Date <= to);
        if (BranchId is { } b)
        {
            q = q.Where(e => e.BranchId == b);
        }

        if (TeamId is { } t)
        {
            q = q.Where(e => e.TeamId == t);
        }

        if (RepId is { } r)
        {
            q = q.Where(e => e.RepId == r);
        }

        if (CustomerId is { } c)
        {
            q = q.Where(e => e.CustomerId == c);
        }

        if (ProductId is { } p)
        {
            q = q.Where(e => e.ProductId == p);
        }

        if (TerritoryId is { } ter)
        {
            q = q.Where(e => e.TerritoryId == ter);
        }

        if (!string.IsNullOrWhiteSpace(Category))
        {
            q = q.Where(e => e.Category == Category);
        }

        // "Partner" = الموزعون والوكلاء معاً مقابل القناة المباشرة
        if (Channel == "Partner")
        {
            q = q.Where(e => e.Channel != Channels.Direct);
        }
        else if (Channel is Channels.Direct or Channels.Distributor or Channels.Agent)
        {
            q = q.Where(e => e.Channel == Channel);
        }

        if (PartnerId is { } partner)
        {
            q = q.Where(e => e.PartnerId == partner);
        }

        return q;
    }
}

public sealed record ProfitTrendPoint(DateOnly Date, decimal NetSales, decimal GrossProfit, decimal NetProfit);

public sealed record ProfitCostSlice(string Key, string Name, decimal Amount);

public sealed record ProfitOverview(
    DateOnly From,
    DateOnly To,
    ProfitStatement Statement,
    ProfitStatement Previous,
    int Invoices,
    int LossInvoices,
    int Customers,
    int VisitsWithoutSale,
    decimal EstimatedShare,
    int OpenAlerts,
    IReadOnlyList<ProfitTrendPoint> Trend,
    IReadOnlyList<ProfitCostSlice> Costs);

public sealed record GetProfitOverviewQuery(ProfitFilter Filter) : IQuery<ProfitOverview>;

internal sealed class GetProfitOverviewHandler(IProfitabilityDbContext db, TimeProvider time) : IQueryHandler<GetProfitOverviewQuery, ProfitOverview>
{
    public async Task<Result<ProfitOverview>> Handle(GetProfitOverviewQuery query, CancellationToken cancellationToken)
    {
        var (from, to) = query.Filter.Period(ProfitClock.Today(time));
        var days = to.DayNumber - from.DayNumber + 1;
        var entries = query.Filter.Apply(db.Entries.AsNoTracking(), from, to);

        var daily = await entries.GroupBy(e => new { e.Date, e.Component })
            .Select(g => new { g.Key.Date, g.Key.Component, Amount = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);
        var statement = ProfitStatement.From(daily.Select(d => (d.Component, d.Amount)));

        var previousEntries = query.Filter.Apply(db.Entries.AsNoTracking(), from.AddDays(-days), from.AddDays(-1));
        var previous = ProfitStatement.From((await previousEntries.GroupBy(e => e.Component)
                .Select(g => new { g.Key, Amount = g.Sum(x => x.Amount) })
                .ToListAsync(cancellationToken))
            .Select(x => (x.Key, x.Amount)));

        // ربحية كل فاتورة أو طلبية شريك (لعدّ الخاسرة) — تجميع في القاعدة
        var invoices = await entries.Where(e => e.Source == ProfitSource.Invoice || e.Source == ProfitSource.PartnerOrder)
            .GroupBy(e => e.SourceId)
            .Select(g => new { Net = g.Sum(x => x.Amount), Customer = g.Max(x => x.CustomerId ?? x.PartnerId) })
            .ToListAsync(cancellationToken);
        var visitsWithoutSale = await entries.Where(e => e.Source == ProfitSource.Visit).Select(e => e.SourceId).Distinct().CountAsync(cancellationToken);
        var estimated = -(await entries.Where(e => e.IsEstimate).SumAsync(e => (decimal?)e.Amount, cancellationToken) ?? 0);
        var openAlerts = await db.Alerts.CountAsync(a => a.AcknowledgedAtUtc == null, cancellationToken);

        var byDay = daily.GroupBy(d => d.Date).ToDictionary(g => g.Key, g => ProfitStatement.From(g.Select(x => (x.Component, x.Amount))));
        var trend = Enumerable.Range(0, days).Select(i =>
        {
            var d = from.AddDays(i);
            var s = byDay.GetValueOrDefault(d) ?? ProfitStatement.Empty;
            return new ProfitTrendPoint(d, s.NetSales, s.GrossProfit, s.NetProfit);
        }).ToList();

        var costs = new List<ProfitCostSlice>
        {
            new("cogs", "تكلفة البضاعة", -statement.Cogs),
            new("discounts", "الخصومات", -statement.Discounts),
            new("trade", "الخصم التجاري للشركاء", -statement.TradeDiscount),
            new("returns", "المرتجعات", -statement.Returns),
            new("field", "الوقود والإهلاك", -(statement.Fuel + statement.Depreciation)),
            new("time", "وقت المندوب", -statement.TimeCost),
            new("estimate", "تقدير ميداني لرحلات لم تُقفل بعد", -statement.FieldEstimate),
            new("credit", "تكلفة الائتمان", -statement.CreditCost),
            new("incentive", "الحوافز الكمية", -statement.Incentive),
            new("transport", "النقل والشحن", -statement.Transport),
            new("promotion", "الترويج", -statement.Promotion),
            new("fixed", "الحصة الثابتة", -statement.FixedCost),
            new("supervision", "حصة المشرف المباشر", -statement.Supervision),
            new("management", "حصة مدير المبيعات", -statement.Management),
            new("region", "الدعم التشغيلي للمنطقة", -statement.RegionSupport),
            new("commission", "العمولة", -statement.Commission),
        };

        // نسبة ما هو تقديري من تكلفة الخدمة (تقدير لحظة البيع أو أيام بلا تتبع)؛ الباقي فعلي من الرحلات المقفلة
        var estimatedShare = statement.CostToServe == 0 ? 0 : Math.Round(estimated / statement.CostToServe * 100, 1);
        return new ProfitOverview(
            from, to, statement, previous, invoices.Count, invoices.Count(i => i.Net < 0), invoices.Select(i => i.Customer).Distinct().Count(),
            visitsWithoutSale, estimatedShare, openAlerts, trend, costs.Where(c => c.Amount != 0).ToList());
    }
}

/// <summary>أبعاد تحليل الربحية (FR-25).</summary>
public enum ProfitDimension
{
    Rep = 0,
    Customer = 1,
    Product = 2,
    Category = 3,
    Territory = 4,
    Team = 5,
    Branch = 6,

    /// <summary>مراكز الربحية (FR-27): المناديب والموزعون والوكلاء في ترتيب واحد بصافي الربح بجوار حجم المبيعات.</summary>
    Center = 7,

    /// <summary>الموزعون والوكلاء (FR-26).</summary>
    Partner = 8,

    /// <summary>القنوات: مناديب الشركة مقابل الموزعين مقابل الوكلاء.</summary>
    Channel = 9,
}

public sealed record ProfitRankRow(
    Guid? Id,
    string Name,
    ProfitStatement Statement,
    int Operations,
    int SalesRank,
    int ProfitRank,
    string? Insight,
    string? Kind = null);

public sealed record ProfitRanking(ProfitDimension Dimension, DateOnly From, DateOnly To, ProfitStatement Total, IReadOnlyList<ProfitRankRow> Rows);

public sealed record GetProfitRankingQuery(ProfitDimension Dimension, ProfitFilter Filter) : IQuery<ProfitRanking>;

internal sealed class GetProfitRankingHandler(IProfitabilityDbContext db, IOrganizationDirectory organization, TimeProvider time)
    : IQueryHandler<GetProfitRankingQuery, ProfitRanking>
{
    public async Task<Result<ProfitRanking>> Handle(GetProfitRankingQuery query, CancellationToken cancellationToken)
    {
        var (from, to) = query.Filter.Period(ProfitClock.Today(time));
        var entries = query.Filter.Apply(db.Entries.AsNoTracking(), from, to);

        IQueryable<Keyed> keyed = query.Dimension switch
        {
            // الموزع عميل للشركة أيضاً: يظهر في بُعد العملاء باسمه
            ProfitDimension.Customer => entries.Select(e => new Keyed { Id = e.CustomerId ?? e.PartnerId, Name = e.CustomerName ?? e.PartnerName, Channel = e.Channel, Component = e.Component, Amount = e.Amount, SourceId = e.SourceId, Source = e.Source }),
            ProfitDimension.Product => entries.Select(e => new Keyed { Id = e.ProductId, Name = e.ProductName, Channel = e.Channel, Component = e.Component, Amount = e.Amount, SourceId = e.SourceId, Source = e.Source }),
            ProfitDimension.Category => entries.Select(e => new Keyed { Id = null, Name = e.Category, Channel = e.Channel, Component = e.Component, Amount = e.Amount, SourceId = e.SourceId, Source = e.Source }),
            ProfitDimension.Territory => entries.Select(e => new Keyed { Id = e.TerritoryId, Name = null, Channel = e.Channel, Component = e.Component, Amount = e.Amount, SourceId = e.SourceId, Source = e.Source }),
            ProfitDimension.Team => entries.Select(e => new Keyed { Id = e.TeamId, Name = null, Channel = e.Channel, Component = e.Component, Amount = e.Amount, SourceId = e.SourceId, Source = e.Source }),
            ProfitDimension.Branch => entries.Select(e => new Keyed { Id = e.BranchId, Name = null, Channel = e.Channel, Component = e.Component, Amount = e.Amount, SourceId = e.SourceId, Source = e.Source }),
            ProfitDimension.Center => entries.Select(e => new Keyed { Id = e.PartnerId ?? e.RepId, Name = e.PartnerName ?? e.RepName, Channel = e.Channel, Component = e.Component, Amount = e.Amount, SourceId = e.SourceId, Source = e.Source }),
            ProfitDimension.Partner => entries.Where(e => e.PartnerId != null).Select(e => new Keyed { Id = e.PartnerId, Name = e.PartnerName, Channel = e.Channel, Component = e.Component, Amount = e.Amount, SourceId = e.SourceId, Source = e.Source }),
            ProfitDimension.Channel => entries.Select(e => new Keyed { Id = null, Name = null, Channel = e.Channel, Component = e.Component, Amount = e.Amount, SourceId = e.SourceId, Source = e.Source }),
            _ => entries.Select(e => new Keyed { Id = e.RepId, Name = e.RepName, Channel = e.Channel, Component = e.Component, Amount = e.Amount, SourceId = e.SourceId, Source = e.Source }),
        };

        var sums = await keyed.GroupBy(k => new { k.Id, k.Name, k.Channel, k.Component })
            .Select(g => new { g.Key.Id, g.Key.Name, g.Key.Channel, g.Key.Component, Amount = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);
        var operations = await keyed
            .Where(k => (k.Source == ProfitSource.Invoice || k.Source == ProfitSource.PartnerOrder) && k.Component == ProfitComponent.GrossSales)
            .GroupBy(k => new { k.Id, k.Name, k.Channel })
            .Select(g => new { g.Key.Id, g.Key.Name, g.Key.Channel, Count = g.Select(x => x.SourceId).Distinct().Count() })
            .ToListAsync(cancellationToken);

        var needsNames = query.Dimension is ProfitDimension.Territory or ProfitDimension.Team or ProfitDimension.Branch;
        var names = needsNames
            ? await organization.GetNamesAsync(sums.Where(s => s.Id != null).Select(s => s.Id!.Value).Distinct().ToList(), cancellationToken)
            : new Dictionary<Guid, string>();

        // التجميع: صاحب المعرّف أو الاسم صف واحد مهما اختلفت قنواته (المنطقة تجمع مناديبها وموزعيها، والصنف
        // يجمع ما باعه المناديب والموزعون)؛ أما ما لا معرّف له ولا اسم فيُفصَل بقناته (تكاليف ميدانية للمناديب
        // مقابل تكاليف قناة الشركاء) كي لا يُخلط ما لا يجتمع. في بُعدَي المراكز والقنوات القناة جزء من الهوية.
        var dim = query.Dimension;
        string? Bucket(Guid? id, string? name, string channel) => dim switch
        {
            ProfitDimension.Center or ProfitDimension.Channel or ProfitDimension.Partner => channel,
            _ when id is null && name is null => channel == Channels.Direct ? Channels.Direct : "Partner",
            _ => null,
        };
        var groups = sums
            .GroupBy(s => new { s.Id, s.Name, Bucket = Bucket(s.Id, s.Name, s.Channel) })
            .Select(g => new
            {
                g.Key.Id,
                Name = g.Key.Name ?? (g.Key.Id is { } id ? names.GetValueOrDefault(id) : null) ?? Unassigned(dim, g.Key.Bucket),
                Kind = dim is ProfitDimension.Center or ProfitDimension.Partner or ProfitDimension.Channel ? g.Key.Bucket : null,
                Statement = ProfitStatement.From(g.Select(x => (x.Component, x.Amount))),
                Ops = operations.Where(o => o.Id == g.Key.Id && o.Name == g.Key.Name && Bucket(o.Id, o.Name, o.Channel) == g.Key.Bucket).Sum(o => o.Count),
            })
            .ToList();

        var salesRank = new int[groups.Count];
        var profitRank = new int[groups.Count];
        var bySales = Enumerable.Range(0, groups.Count).OrderByDescending(i => groups[i].Statement.NetSales).ToList();
        var byProfit = Enumerable.Range(0, groups.Count).OrderByDescending(i => groups[i].Statement.NetProfit).ToList();
        for (var r = 0; r < groups.Count; r++)
        {
            salesRank[bySales[r]] = r + 1;
            profitRank[byProfit[r]] = r + 1;
        }

        var rows = byProfit
            .Select(i => new ProfitRankRow(
                groups[i].Id, groups[i].Name, groups[i].Statement, groups[i].Ops, salesRank[i], profitRank[i],
                Insight(groups[i].Statement, salesRank[i], profitRank[i], groups.Count), groups[i].Kind))
            .ToList();

        return new ProfitRanking(query.Dimension, from, to, ProfitStatement.From(sums.Select(s => (s.Component, s.Amount))), rows);
    }

    private static string Unassigned(ProfitDimension d, string? bucket) => (d, bucket) switch
    {
        (ProfitDimension.Channel, Channels.Direct) => "مناديب الشركة (القناة المباشرة)",
        (ProfitDimension.Channel, Channels.Distributor) => "الموزعون",
        (ProfitDimension.Channel, Channels.Agent) => "الوكلاء",
        (ProfitDimension.Product or ProfitDimension.Category, "Partner") => "حملات ترويج الشركاء (لا تخص صنفاً)",
        (ProfitDimension.Product or ProfitDimension.Category, _) => "تكاليف ميدانية غير موزعة على صنف",
        (ProfitDimension.Customer, _) => "تكاليف على مستوى المندوب",
        (_, "Partner") => "قناة الموزعين والوكلاء",
        _ => "غير محدد",
    };

    /// <summary>
    /// قراءة الصف بلغة المدير: الفجوة بين ترتيب المبيعات وترتيب صافي الربح هي جوهر الفكرة (الفرضية 1):
    /// الأعلى مبيعاً ليس بالضرورة الأعلى ربحاً.
    /// </summary>
    private static string? Insight(ProfitStatement s, int salesRank, int profitRank, int count)
    {
        if (s.NetSales <= 0 && s.NetProfit < 0)
        {
            return "تكلفة خدمة بلا مبيعات";
        }

        var top = Math.Max(1, (int)Math.Ceiling(count / 3.0));
        if (salesRank <= top && s.NetProfit < 0)
        {
            return "مبيعات عالية وصافي ربح سالب";
        }

        if (profitRank - salesRank >= Math.Max(2, count / 3))
        {
            return "ترتيبه في الربح أدنى بكثير من ترتيبه في المبيعات";
        }

        if (salesRank - profitRank >= Math.Max(2, count / 3))
        {
            return "ربحية تفوق حجم مبيعاته";
        }

        return s.NetMargin < 0 ? "خاسر" : null;
    }

    private sealed class Keyed
    {
        public Guid? Id { get; init; }

        public string? Name { get; init; }

        public string Channel { get; init; } = Channels.Direct;

        public ProfitComponent Component { get; init; }

        public decimal Amount { get; init; }

        public Guid SourceId { get; init; }

        public ProfitSource Source { get; init; }
    }
}

public sealed record ProfitOperationRow(
    Guid SourceId, string Source, string Number, DateOnly Date, string RepName, string? CustomerName,
    decimal NetSales, decimal GrossProfit, decimal CostToServe, decimal NetProfit, decimal Margin, bool Estimated, string Channel = Channels.Direct);

public sealed record GetProfitOperationsQuery(ProfitFilter Filter, bool LossOnly, string? Search, int Page = 1, int PageSize = 25)
    : IQuery<PagedResult<ProfitOperationRow>>;

internal sealed class GetProfitOperationsHandler(IProfitabilityDbContext db, TimeProvider time)
    : IQueryHandler<GetProfitOperationsQuery, PagedResult<ProfitOperationRow>>
{
    public async Task<Result<PagedResult<ProfitOperationRow>>> Handle(GetProfitOperationsQuery query, CancellationToken cancellationToken)
    {
        var (from, to) = query.Filter.Period(ProfitClock.Today(time));
        var entries = query.Filter.Apply(db.Entries.AsNoTracking(), from, to);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            entries = entries.Where(e => e.SourceNumber.Contains(term) || (e.CustomerName != null && e.CustomerName.Contains(term))
                                         || (e.RepName != null && e.RepName.Contains(term)) || (e.PartnerName != null && e.PartnerName.Contains(term)));
        }

        // العملية الواحدة صف واحد ولو توزعت قيودها على أيام (حملة ترويج تُحمَّل يوماً بيوم)
        var ops = entries
            .GroupBy(e => new { e.SourceId, e.Source, e.SourceNumber, RepName = e.RepName ?? e.PartnerName, CustomerName = e.CustomerName ?? e.PartnerName, e.Channel })
            .Select(g => new
            {
                g.Key.SourceId,
                g.Key.Source,
                g.Key.SourceNumber,
                Date = g.Min(x => x.Date),
                g.Key.RepName,
                g.Key.CustomerName,
                g.Key.Channel,
                NetSales = g.Sum(x => x.Component == ProfitComponent.GrossSales || x.Component == ProfitComponent.Discount || x.Component == ProfitComponent.TradeDiscount || x.Component == ProfitComponent.ReturnedSales ? x.Amount : 0),
                Goods = g.Sum(x => x.Component == ProfitComponent.Cogs || x.Component == ProfitComponent.ReturnedCogs ? x.Amount : 0),
                Estimate = g.Sum(x => x.IsEstimate ? x.Amount : 0),
                Net = g.Sum(x => x.Amount),
            });
        if (query.LossOnly)
        {
            ops = ops.Where(o => o.Net < 0);
        }

        var total = await ops.CountAsync(cancellationToken);
        var size = Math.Clamp(query.PageSize, 5, 100);
        var page = Math.Max(1, query.Page);
        var rows = await (query.LossOnly ? ops.OrderBy(o => o.Net) : ops.OrderByDescending(o => o.Date).ThenBy(o => o.SourceNumber))
            .Skip((page - 1) * size).Take(size)
            .ToListAsync(cancellationToken);

        return new PagedResult<ProfitOperationRow>(
            rows.Select(o => new ProfitOperationRow(
                o.SourceId, o.Source.ToString(), o.SourceNumber, o.Date, o.RepName ?? "—", o.CustomerName, o.NetSales, o.NetSales + o.Goods,
                o.NetSales + o.Goods - o.Net, o.Net, o.NetSales == 0 ? 0 : Math.Round(o.Net / o.NetSales * 100, 1), o.Estimate != 0, o.Channel)).ToList(),
            page, size, total);
    }
}

public sealed record ProfitEntryView(
    Guid Id, string Component, string ComponentName, decimal Amount, string? ProductName, decimal Quantity, string? Basis,
    IReadOnlyList<string> Parameters, bool IsEstimate, DateTime CreatedAtUtc);

public sealed record ProfitLineView(Guid? ProductId, string ProductName, string? Category, decimal Quantity, ProfitStatement Statement);

public sealed record ParameterUse(string Token, string Key, string Name, string Unit, decimal Value, DateOnly EffectiveFrom, DateOnly? EffectiveTo);

public sealed record ProfitAlertView(
    Guid Id, Guid InvoiceId, string InvoiceNumber, DateOnly Date, string RepName, string CustomerName, decimal NetSales, decimal NetProfit,
    string Reasons, DateTime CreatedAtUtc, DateTime? AcknowledgedAtUtc, string? AcknowledgedByName);

public sealed record ProfitOperationDetail(
    Guid SourceId, string Source, string Number, DateOnly Date, string RepName, string? CustomerName, string? TerritoryName,
    ProfitStatement Statement, bool Estimated, IReadOnlyList<ProfitLineView> Lines, IReadOnlyList<ProfitEntryView> Entries,
    IReadOnlyList<ParameterUse> Parameters, ProfitAlertView? Alert, string Channel = Channels.Direct, string? PartnerName = null);

public sealed record GetProfitOperationQuery(Guid SourceId) : IQuery<ProfitOperationDetail>;

/// <summary>
/// تفصيل ربحية عملية (UC-14): كل قيد بأساس احتسابه ونسخ المعاملات التي احتُسب بها (BR-16)،
/// وربح كل صنف فيها، وهل ما زالت حصتها الميدانية تقديرية أم فعلية بعد إقفال الرحلة.
/// </summary>
internal sealed class GetProfitOperationHandler(IProfitabilityDbContext db, IOrganizationDirectory organization)
    : IQueryHandler<GetProfitOperationQuery, ProfitOperationDetail>
{
    public async Task<Result<ProfitOperationDetail>> Handle(GetProfitOperationQuery query, CancellationToken cancellationToken)
    {
        var entries = await db.Entries.AsNoTracking().Where(e => e.SourceId == query.SourceId)
            .OrderBy(e => e.CreatedAtUtc).ThenBy(e => e.Component)
            .ToListAsync(cancellationToken);
        if (entries.Count == 0)
        {
            return ProfitabilityErrors.OperationNotFound;
        }

        var head = entries[0];
        var tokens = entries.Where(e => e.ParameterRefs != null)
            .SelectMany(e => e.ParameterRefs!.Split(',', StringSplitOptions.RemoveEmptyEntries))
            .Where(t => t != "default")
            .ToHashSet();
        var versions = await db.CostParameters.AsNoTracking().Where(p => p.CompanyId == head.CompanyId).ToListAsync(cancellationToken);
        var uses = versions.Where(v => tokens.Contains(v.Id.ToString("N")[..8]))
            .Select(v =>
            {
                var def = CostKeys.Find(v.Key);
                return new ParameterUse(v.Id.ToString("N")[..8], v.Key, def?.Name ?? v.Key, def?.Unit ?? string.Empty, v.Value, v.EffectiveFrom, v.EffectiveTo);
            })
            .OrderBy(u => u.Name)
            .ToList();
        var byToken = uses.ToDictionary(u => u.Token, u => u.Name);

        var lines = entries.Where(e => e.ProductId != null)
            .GroupBy(e => e.ProductId)
            .Select(g => new ProfitLineView(
                g.Key, g.First().ProductName ?? "—", g.First().Category, g.Where(x => x.Component == ProfitComponent.GrossSales || x.Component == ProfitComponent.ReturnedSales).Sum(x => x.Quantity),
                ProfitStatement.From(g.Select(x => (x.Component, x.Amount)))))
            .OrderByDescending(l => l.Statement.NetSales)
            .ToList();

        var territory = head.TerritoryId is { } t ? (await organization.GetNamesAsync([t], cancellationToken)).GetValueOrDefault(t) : null;
        var alert = await db.Alerts.AsNoTracking().Where(a => a.InvoiceId == query.SourceId).Select(AlertProjection.View).FirstOrDefaultAsync(cancellationToken);

        var statement = ProfitStatement.From(entries.Select(e => (e.Component, e.Amount)));
        return new ProfitOperationDetail(
            head.SourceId, head.Source.ToString(), head.SourceNumber, head.Date, head.RepName ?? head.PartnerName ?? "—", head.CustomerName ?? head.PartnerName, territory,
            statement, entries.Where(e => e.IsEstimate).Sum(e => e.Amount) != 0, lines,
            entries.Select(e => new ProfitEntryView(
                e.Id, e.Component.ToString(), ProfitComponents.Name(e.Component), e.Amount, e.ProductName, e.Quantity, e.Basis,
                (e.ParameterRefs ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x == "default" ? "القيمة الافتراضية" : byToken.GetValueOrDefault(x, x)).Distinct().ToList(),
                e.IsEstimate, e.CreatedAtUtc)).ToList(),
            uses, alert, head.Channel, head.PartnerName);
    }
}

internal static class AlertProjection
{
    public static readonly System.Linq.Expressions.Expression<Func<ProfitAlert, ProfitAlertView>> View = a => new ProfitAlertView(
        a.Id, a.InvoiceId, a.InvoiceNumber, a.Date, a.RepName, a.CustomerName, a.NetSales, a.NetProfit, a.Reasons, a.CreatedAtUtc,
        a.AcknowledgedAtUtc, a.AcknowledgedByName);
}

public sealed record ProfitAlertsResult(int Open, int Total, decimal OpenLoss, IReadOnlyList<ProfitAlertView> Items);

public sealed record GetProfitAlertsQuery(bool OpenOnly) : IQuery<ProfitAlertsResult>;

internal sealed class GetProfitAlertsHandler(IProfitabilityDbContext db) : IQueryHandler<GetProfitAlertsQuery, ProfitAlertsResult>
{
    public async Task<Result<ProfitAlertsResult>> Handle(GetProfitAlertsQuery query, CancellationToken cancellationToken)
    {
        var alerts = db.Alerts.AsNoTracking();
        var open = await alerts.CountAsync(a => a.AcknowledgedAtUtc == null, cancellationToken);
        var total = await alerts.CountAsync(cancellationToken);
        var openLoss = await alerts.Where(a => a.AcknowledgedAtUtc == null).SumAsync(a => (decimal?)a.NetProfit, cancellationToken) ?? 0;
        var items = await (query.OpenOnly ? alerts.Where(a => a.AcknowledgedAtUtc == null) : alerts)
            .OrderByDescending(a => a.CreatedAtUtc).ThenBy(a => a.NetProfit)
            .Take(200)
            .Select(AlertProjection.View)
            .ToListAsync(cancellationToken);
        return new ProfitAlertsResult(open, total, openLoss, items);
    }
}

public sealed record AcknowledgeProfitAlertCommand(Guid Id) : ICommand;

/// <summary>الاطلاع على الإنذار: يُغلق من قائمة المفتوح ويبقى في السجل باسم من اطّلع ووقته.</summary>
internal sealed class AcknowledgeProfitAlertHandler(IProfitabilityDbContext db, ICurrentUser user, TimeProvider time)
    : ICommandHandler<AcknowledgeProfitAlertCommand>
{
    public async Task<Result> Handle(AcknowledgeProfitAlertCommand command, CancellationToken cancellationToken)
    {
        var alert = await db.Alerts.FirstOrDefaultAsync(a => a.Id == command.Id, cancellationToken);
        if (alert is null)
        {
            return Result.Failure(ProfitabilityErrors.AlertNotFound);
        }

        alert.Acknowledge(user.FullName ?? "—", time.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
