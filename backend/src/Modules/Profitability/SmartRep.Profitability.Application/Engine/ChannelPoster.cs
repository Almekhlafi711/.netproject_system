using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Events;
using SmartRep.Profitability.Application.Abstractions;
using SmartRep.Profitability.Application.Costs;
using SmartRep.Profitability.Domain.Costs;
using SmartRep.Profitability.Domain.Ledger;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Profitability.Application.Engine;

/// <summary>
/// تحميل عمليات قناة الموزعين والوكلاء على مراكز ربحيتهم (FR-26، الجدول 3-5)، وتصحيح تكلفة الائتمان عند التحصيل
/// لكل القنوات (FR-24). مثل <see cref="ProfitPoster"/>: لا يحفظ بنفسه، وكل عملية تُعالج مرة واحدة بعلامتها.
/// </summary>
public sealed class ChannelPoster(IProfitabilityDbContext db, ParameterResolver parameters, TimeProvider time)
{
    public const string OrderKind = "porder";
    public const string ReturnKind = "preturn";
    public const string ShipmentKind = "ship";
    public const string PromotionKind = "promo";
    public const string CollectionKind = "collect";

    private IQueryable<ProfitEntry> Ledger => db.Entries.IgnoreQueryFilters([QueryFilters.DataScope]);

    /// <summary>طلبية الشريك: إيرادها وخصمها التجاري وتكلفة بضاعتها وتمويل ائتمانها، وحافز الشهر المعاد احتسابه. تعيد إنذاراً إن خسرت.</summary>
    public async Task<ProfitAlert?> PostOrderAsync(PartnerOrderPostedEvent e, CancellationToken cancellationToken)
    {
        if (await PostedAsync(OrderKind, e.OrderId, cancellationToken))
        {
            return null;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var p = await parameters.ForAsync(e.CompanyId, e.Date, cancellationToken);
        var op = OperationRef.ForPartner(e.CompanyId, e.BranchId, e.Partner.PartnerId, e.Partner.PartnerName, e.Partner.Kind, e.Partner.TerritoryId, e.Date, ProfitSource.PartnerOrder, e.OrderId, e.Number);
        var entries = ProfitEngine.ForPartnerOrder(e, p).Select(d => ProfitEntry.Create(op, d, now)).ToList();
        db.Entries.AddRange(entries);

        var lines = e.Lines.Select(l => new WeightedLine(l.ProductId, l.ProductName, l.Category, l.Net)).ToList();
        var incentive = await IncentiveAsync(op, e.Partner.PartnerId, e.Date, e.Tiers, lines, now, cancellationToken);
        db.Postings.Add(ProfitPosting.Of(OrderKind, e.OrderId, now));

        var statement = ProfitStatement.From(entries.Concat(incentive).Select(x => (x.Component, x.Amount)));
        if (statement.NetProfit >= 0)
        {
            return null;
        }

        var alert = ProfitAlert.ForInvoice(op, statement.NetSales, statement.NetProfit, ProfitComponents.LossReasons(statement), now);
        db.Alerts.Add(alert);
        return alert;
    }

    /// <summary>مرتجع الشريك: عكس الصافي والتكلفة، وإعادة احتساب حافز الشهر (المرتجع يُنزل الكمية وقد يُنزل الشريحة).</summary>
    public async Task PostReturnAsync(PartnerReturnPostedEvent e, CancellationToken cancellationToken)
    {
        if (await PostedAsync(ReturnKind, e.ReturnId, cancellationToken))
        {
            return;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var p = await parameters.ForAsync(e.CompanyId, e.Date, cancellationToken);
        var op = OperationRef.ForPartner(e.CompanyId, e.BranchId, e.Partner.PartnerId, e.Partner.PartnerName, e.Partner.Kind, e.Partner.TerritoryId, e.Date, ProfitSource.PartnerReturn, e.ReturnId, e.Number);
        db.Entries.AddRange(ProfitEngine.ForPartnerReturn(e, p).Select(d => ProfitEntry.Create(op, d, now)));
        var lines = e.Lines.Select(l => new WeightedLine(l.ProductId, l.ProductName, l.Category, l.Net)).ToList();
        await IncentiveAsync(op, e.Partner.PartnerId, e.Date, e.Tiers, lines, now, cancellationToken);
        db.Postings.Add(ProfitPosting.Of(ReturnKind, e.ReturnId, now));
    }

    /// <summary>الشحنة: تكلفتها على الطلبيات التي نقلتها بنسبة صافي سطورها. false إن لم تُحمَّل الطلبيات بعد (يُعاد لاحقاً).</summary>
    public async Task<bool> PostShipmentAsync(ShipmentRecordedEvent e, CancellationToken cancellationToken)
    {
        if (await PostedAsync(ShipmentKind, e.ShipmentId, cancellationToken))
        {
            return true;
        }

        var lines = await DocumentLinesAsync(e.OrderIds, cancellationToken);
        if (lines.Count == 0 || lines.Select(l => l.Op.SourceId).Distinct().Count() != e.OrderIds.Distinct().Count())
        {
            return false;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var parts = ProfitEngine.Allocate(lines.Select(l => l.Net).ToList(), e.Cost);
        var basis = $"شحنة {e.Number} ({e.Carrier}): {N(e.Cost)} موزعة على {e.OrderIds.Count} طلبية بنسبة قيمة سطورها";
        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            db.Entries.Add(ProfitEntry.Create(l.Op, new EntryDraft(ProfitComponent.Transport, -parts[i], l.ProductId, l.ProductName, l.Category, 0, basis), now));
        }

        db.Postings.Add(ProfitPosting.Of(ShipmentKind, e.ShipmentId, now));
        return true;
    }

    /// <summary>الحملة الترويجية: تكلفتها على مركز ربحية الشريك موزعة بالتساوي على أيام الحملة.</summary>
    public async Task PostPromotionAsync(PromotionRecordedEvent e, CancellationToken cancellationToken)
    {
        if (await PostedAsync(PromotionKind, e.CampaignId, cancellationToken))
        {
            return;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var days = e.End.DayNumber - e.Start.DayNumber + 1;
        var daily = ProfitEngine.SpreadDaily(e.Cost, days);
        for (var i = 0; i < days; i++)
        {
            var op = OperationRef.ForPartner(
                e.CompanyId, e.BranchId, e.Partner.PartnerId, e.Partner.PartnerName, e.Partner.Kind, e.Partner.TerritoryId, e.Start.AddDays(i), ProfitSource.Promotion, e.CampaignId, e.Number);
            db.Entries.Add(ProfitEntry.Create(op, new EntryDraft(
                ProfitComponent.Promotion, -daily[i], Basis: $"«{e.Name}»: {N(e.Cost)} ÷ {days} يوماً (اليوم {i + 1})"), now));
        }

        db.Postings.Add(ProfitPosting.Of(PromotionKind, e.CampaignId, now));
    }

    /// <summary>
    /// التحصيل (FR-24): لكل مستند آجل يُصحَّح تمويل الائتمان بالمدة الفعلية من تاريخه إلى تاريخ التحصيل، ويُحمَّل الفرق
    /// على المستند نفسه (فاتورة مندوب أو طلبية شريك) فتتحدث ربحيته وربحية عميله ومندوبه أو شريكه.
    /// false إن لم يُحمَّل أحد المستندات بعد (يُعاد لاحقاً).
    /// </summary>
    public async Task<bool> PostCollectionAsync(CollectionPostedEvent e, CancellationToken cancellationToken)
    {
        if (await PostedAsync(CollectionKind, e.ReceiptId, cancellationToken))
        {
            return true;
        }

        var credit = e.Allocations.Where(a => a.IsCredit && a.Amount > 0).ToList();
        var lines = await DocumentLinesAsync(credit.Select(a => a.DocumentId).ToList(), cancellationToken);
        if (credit.Select(a => a.DocumentId).Distinct().Any(id => lines.All(l => l.Op.SourceId != id)))
        {
            return false;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var ids = credit.Select(a => a.DocumentId).ToList();
        var accruals = await db.CreditAccruals.Where(x => ids.Contains(x.DocumentId)).ToDictionaryAsync(x => x.DocumentId, cancellationToken);
        foreach (var a in credit)
        {
            var doc = lines.Where(l => l.Op.SourceId == a.DocumentId).ToList();
            var p = await parameters.ForAsync(e.CompanyId, a.DocumentDate, cancellationToken);
            var rate = p[CostKeys.CapitalRate];
            var days = e.Date.DayNumber - a.DocumentDate.DayNumber;

            // أيام التأخر التي حمّلها التحميل الليلي على رصيد المستند (وفيه هذا المبلغ) لا تُحمَّل مرة ثانية
            var accruedLate = accruals.TryGetValue(a.DocumentId, out var acc) ? acc.AccruedLateDays : 0;
            var delta = ProfitEngine.CreditTrueUp(a.Amount, days, a.TermDays, rate, accruedLate);
            if (delta == 0)
            {
                continue;
            }

            var parts = ProfitEngine.Allocate(doc.Select(l => l.Net).ToList(), delta);
            var basis = delta > 0
                ? $"تحصيل {e.Number}: {N(a.Amount)} بعد {days} يوماً مقابل أجل {a.TermDays}: تأخير {days - a.TermDays} يوماً × {N(rate)}% سنوياً"
                  + (accruedLate > 0 ? $" (حُمّل منها {accruedLate} يوماً سلفاً بالتحميل اليومي)" : string.Empty)
                : accruedLate > 0
                    ? $"تحصيل {e.Number}: {N(a.Amount)} بتاريخ يسبق آخر تحميل يومي للتأخر: رد ما حُمّل زائداً"
                    : $"تحصيل {e.Number}: {N(a.Amount)} بعد {Math.Max(0, days)} يوماً فقط من أجل {a.TermDays}: وفر تمويل";
            for (var i = 0; i < doc.Count; i++)
            {
                var l = doc[i];
                db.Entries.Add(ProfitEntry.Create(l.Op, new EntryDraft(ProfitComponent.CreditCost, -parts[i], l.ProductId, l.ProductName, l.Category, 0, basis, p.Ref(CostKeys.CapitalRate)), now));
            }
        }

        db.Postings.Add(ProfitPosting.Of(CollectionKind, e.ReceiptId, now));
        return true;
    }

    /// <summary>
    /// تكلفة حمل الدين المتأخر (FR-24): كل مستند آجل تجاوز أجله وعليه رصيد يُحمَّل تكلفة الفرصة البديلة لأيام تأخره منذ آخر
    /// تحميل، مؤرخةً بيوم التحميل فتظهر في فترتها، وموزعة على أسطره فتتحدث ربحية عميله ومندوبه أو شريكه يوماً بعد يوم.
    /// آمن للتكرار: لا يُحمَّل يوم مرتين. يعيد عدد المستندات المحمّلة.
    /// </summary>
    public async Task<int> AccrueOverdueAsync(Guid companyId, IReadOnlyList<OpenCreditDocument> documents, DateOnly today, CancellationToken cancellationToken)
    {
        var overdue = documents.Where(d => d.DueDate < today && d.Balance > 0).ToList();
        if (overdue.Count == 0)
        {
            return 0;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var p = await parameters.ForAsync(companyId, today, cancellationToken);
        var rate = p[CostKeys.CapitalRate];
        var ids = overdue.Select(d => d.DocumentId).ToList();
        var accruals = await db.CreditAccruals.Where(a => ids.Contains(a.DocumentId)).ToDictionaryAsync(a => a.DocumentId, cancellationToken);
        var lines = (await DocumentLinesAsync(ids, cancellationToken)).ToLookup(l => l.Op.SourceId);

        var charged = 0;
        foreach (var d in overdue)
        {
            var doc = lines[d.DocumentId].ToList();
            if (doc.Count == 0)
            {
                continue; // لم تُحتسب ربحية المستند بعد
            }

            if (!accruals.TryGetValue(d.DocumentId, out var accrual))
            {
                accrual = CreditAccrual.Start(companyId, d.DocumentId, d.DueDate);
                db.CreditAccruals.Add(accrual);
            }

            var from = accrual.AccruedThrough > d.DueDate ? accrual.AccruedThrough : d.DueDate;
            var days = today.DayNumber - from.DayNumber;
            var amount = ProfitEngine.OverdueCarry(d.Balance, days, rate);
            if (amount == 0)
            {
                continue;
            }

            var basis = $"دين متأخر: رصيد {N(d.Balance)} × {N(rate)}% سنوياً × {days} يوماً ÷ 365 (من {from:yyyy-MM-dd} إلى {today:yyyy-MM-dd}، الاستحقاق {d.DueDate:yyyy-MM-dd})";
            var parts = ProfitEngine.Allocate(doc.Select(l => l.Net).ToList(), amount);
            for (var i = 0; i < doc.Count; i++)
            {
                var l = doc[i];
                db.Entries.Add(ProfitEntry.Create(l.Op with { Date = today }, new EntryDraft(
                    ProfitComponent.CreditCost, -parts[i], l.ProductId, l.ProductName, l.Category, 0, basis, p.Ref(CostKeys.CapitalRate)), now));
            }

            accrual.Advance(today, amount);
            charged++;
        }

        return charged;
    }

    /// <summary>
    /// حافز الشهر: يُعاد احتساب المستحق من كمية الشهر وصافيه (بعد المرتجعات) وفق الشرائح، ويُحمَّل الفرق عما سبق تحميله
    /// على العملية الحالية بنسبة سطورها.
    /// </summary>
    private async Task<List<ProfitEntry>> IncentiveAsync(
        OperationRef op, Guid partnerId, DateOnly date, IReadOnlyList<IncentiveTierFact> tiers, List<WeightedLine> lines, DateTime now,
        CancellationToken cancellationToken)
    {
        var from = new DateOnly(date.Year, date.Month, 1);
        var to = from.AddMonths(1).AddDays(-1);
        static bool Relevant(ProfitEntry x) => x.Component is ProfitComponent.GrossSales or ProfitComponent.TradeDiscount or ProfitComponent.ReturnedSales or ProfitComponent.Incentive;
        var saved = await Ledger
            .Where(x => x.PartnerId == partnerId && x.Date >= from && x.Date <= to
                        && (x.Component == ProfitComponent.GrossSales || x.Component == ProfitComponent.TradeDiscount
                            || x.Component == ProfitComponent.ReturnedSales || x.Component == ProfitComponent.Incentive))
            .ToListAsync(cancellationToken);
        var month = saved.Concat(db.Entries.Local.Where(x => x.PartnerId == partnerId && x.Date >= from && x.Date <= to && Relevant(x))).DistinctBy(x => x.Id).ToList();

        var quantity = month.Where(x => x.Component is ProfitComponent.GrossSales or ProfitComponent.ReturnedSales).Sum(x => x.Quantity);
        var net = month.Where(x => x.Component != ProfitComponent.Incentive).Sum(x => x.Amount);
        var charged = -month.Where(x => x.Component == ProfitComponent.Incentive).Sum(x => x.Amount);
        var (due, pct) = ProfitEngine.IncentiveDue(quantity, net, tiers);
        var delta = due - charged;
        if (delta == 0 || lines.Count == 0)
        {
            return [];
        }

        var basis = pct > 0
            ? $"حافز {date:yyyy-MM}: {N(quantity)} وحدة بلغت شريحة {N(pct)}% × صافي المسحوبات {N(net)} = {N(due)} (محمَّل سابقاً {N(charged)})"
            : $"حافز {date:yyyy-MM}: {N(quantity)} وحدة دون أول شريحة؛ يُعكس المحمَّل سابقاً {N(charged)}";
        var added = ProfitEngine.Spread(lines, delta, ProfitComponent.Incentive, basis, null).Select(d => ProfitEntry.Create(op, d, now)).ToList();
        db.Entries.AddRange(added);
        return added;
    }

    /// <summary>سطور مستندات محمّلة في الدفتر (فاتورة أو طلبية): صافي كل صنف وهوية عمليته، للتوزيع النسبي.</summary>
    private async Task<List<DocLine>> DocumentLinesAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken cancellationToken)
    {
        if (documentIds.Count == 0)
        {
            return [];
        }

        var saved = await Ledger
            .Where(x => documentIds.Contains(x.SourceId) && (x.Source == ProfitSource.Invoice || x.Source == ProfitSource.PartnerOrder)
                        && (x.Component == ProfitComponent.GrossSales || x.Component == ProfitComponent.Discount || x.Component == ProfitComponent.TradeDiscount)
                        && x.ProductId != null)
            .ToListAsync(cancellationToken);
        var local = db.Entries.Local.Where(x => documentIds.Contains(x.SourceId) && x.Source is ProfitSource.Invoice or ProfitSource.PartnerOrder
                                                && x.Component is ProfitComponent.GrossSales or ProfitComponent.Discount or ProfitComponent.TradeDiscount && x.ProductId != null);
        return saved.Concat(local).DistinctBy(x => x.Id)
            .GroupBy(x => new { x.SourceId, x.ProductId })
            .Select(g => new DocLine(OperationRef.Of(g.First()), g.Key.ProductId, g.First().ProductName, g.First().Category, g.Sum(x => x.Amount)))
            .OrderBy(l => l.Op.SourceId).ThenBy(l => l.ProductName)
            .ToList();
    }

    private async Task<bool> PostedAsync(string kind, Guid sourceId, CancellationToken cancellationToken) =>
        db.Postings.Local.Any(x => x.Kind == kind && x.SourceId == sourceId)
        || await db.Postings.AnyAsync(x => x.Kind == kind && x.SourceId == sourceId, cancellationToken);

    private static string N(decimal v) => v.ToString("#,0.##", CultureInfo.InvariantCulture);

    private sealed record DocLine(OperationRef Op, Guid? ProductId, string? ProductName, string? Category, decimal Net);
}

// ---------------------------------------------------------------------------
// معالجات أحداث القناة والتحصيل (من الـ Outbox في الخلفية)
// ---------------------------------------------------------------------------

internal sealed class PartnerOrderProfitHandler(ChannelPoster poster, IProfitabilityDbContext db, ProfitAlertNotifier alerts) : IDomainEventHandler<PartnerOrderPostedEvent>
{
    public async Task Handle(PartnerOrderPostedEvent domainEvent, CancellationToken cancellationToken)
    {
        var alert = await poster.PostOrderAsync(domainEvent, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        if (alert is not null)
        {
            await alerts.NotifyAsync(alert, cancellationToken);
        }
    }
}

internal sealed class PartnerReturnProfitHandler(ChannelPoster poster, IProfitabilityDbContext db) : IDomainEventHandler<PartnerReturnPostedEvent>
{
    public async Task Handle(PartnerReturnPostedEvent domainEvent, CancellationToken cancellationToken)
    {
        await poster.PostReturnAsync(domainEvent, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }
}

internal sealed class ShipmentProfitHandler(ChannelPoster poster, IProfitabilityDbContext db) : IDomainEventHandler<ShipmentRecordedEvent>
{
    public async Task Handle(ShipmentRecordedEvent domainEvent, CancellationToken cancellationToken)
    {
        // الطلبية لم تُحمَّل بعد (حدثها في الطابور نفسه): فشل مؤقت يعيد الـ Outbox محاولته
        if (!await poster.PostShipmentAsync(domainEvent, cancellationToken))
        {
            throw new InvalidOperationException($"طلبيات الشحنة {domainEvent.Number} لم تُحتسب ربحيتها بعد؛ ستُعاد المحاولة.");
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}

internal sealed class PromotionProfitHandler(ChannelPoster poster, IProfitabilityDbContext db) : IDomainEventHandler<PromotionRecordedEvent>
{
    public async Task Handle(PromotionRecordedEvent domainEvent, CancellationToken cancellationToken)
    {
        await poster.PostPromotionAsync(domainEvent, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }
}

internal sealed class CollectionProfitHandler(ChannelPoster poster, IProfitabilityDbContext db) : IDomainEventHandler<CollectionPostedEvent>
{
    public async Task Handle(CollectionPostedEvent domainEvent, CancellationToken cancellationToken)
    {
        if (!await poster.PostCollectionAsync(domainEvent, cancellationToken))
        {
            throw new InvalidOperationException($"مستندات السند {domainEvent.Number} لم تُحتسب ربحيتها بعد؛ ستُعاد المحاولة.");
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
