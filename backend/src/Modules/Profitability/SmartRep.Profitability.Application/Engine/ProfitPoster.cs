using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Events;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Profitability.Application.Abstractions;
using SmartRep.Profitability.Application.Costs;
using SmartRep.Profitability.Domain.Costs;
using SmartRep.Profitability.Domain.Ledger;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Profitability.Application.Engine;

/// <summary>
/// محرك التكلفة اللحظي (FR-24، UC-14): يحوّل كل عملية مرحّلة إلى قيود ربحية في الخلفية.
/// <list type="bullet">
/// <item>الفاتورة: إيرادها وخصمها وتكلفة بضاعتها وعمولتها وتكلفة ائتمانها، وتقدير لحصتها الميدانية حتى تُقفل الرحلة.</item>
/// <item>المرتجع: عكس الإيراد والتكلفة بالقيم الأصلية (BR-15).</item>
/// <item>إقفال الرحلة: التكلفة الفعلية (المسافة المقطوعة ومدة كل زيارة وحصة اليوم الثابتة والهيكلية) تحل محل التقدير.</item>
/// </list>
/// لا يحفظ بنفسه: المستدعي (معالج الحدث أو الاحتساب الأولي) يحفظ دفعة واحدة. كل عملية تُعالج مرة واحدة
/// (علامة <see cref="ProfitPosting"/>)، فتكرار الحدث لا يكرر القيود.
/// </summary>
public sealed class ProfitPoster(IProfitabilityDbContext db, ParameterResolver parameters, ICustomerDirectory customers, TimeProvider time)
{
    private IQueryable<ProfitEntry> Ledger => db.Entries.IgnoreQueryFilters([QueryFilters.DataScope]);

    /// <summary>يحمّل الفاتورة بتكاليفها، ويعيد إنذاراً إن كان صافي ربحها سالباً (BR-18).</summary>
    public async Task<ProfitAlert?> PostInvoiceAsync(InvoicePostedEvent e, CancellationToken cancellationToken)
    {
        if (await PostedAsync(PostingKinds.Invoice, e.InvoiceId, cancellationToken))
        {
            return null;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var p = await parameters.ForAsync(e.CompanyId, e.Date, cancellationToken);
        var territory = (await customers.GetTerritoriesAsync([e.CustomerId], cancellationToken)).GetValueOrDefault(e.CustomerId);

        // التقدير الميداني مرة واحدة لكل زيارة، ولا تقدير إن كانت الرحلة قد أُقفلت وحُمّلت بتكلفتها الفعلية
        var tripPosted = e.TripId is { } tripId && await PostedAsync(PostingKinds.Trip, tripId, cancellationToken);
        var chargeEstimate = !tripPosted && (e.VisitId is not { } visitId || !await HasVisitEstimateAsync(visitId, cancellationToken));

        var drafts = ProfitEngine.ForInvoice(e, p, chargeEstimate);
        var op = new OperationRef(
            e.CompanyId, e.BranchId, e.TeamId, e.RepId, e.RepName, e.CustomerId, e.CustomerName, territory,
            e.Date, ProfitSource.Invoice, e.InvoiceId, e.Number, e.VisitId, e.TripId);
        var entries = drafts.Select(d => ProfitEntry.Create(op, d, now)).ToList();
        db.Entries.AddRange(entries);
        db.Postings.Add(ProfitPosting.Of(PostingKinds.Invoice, e.InvoiceId, now));

        var statement = ProfitStatement.From(entries.Select(x => (x.Component, x.Amount)));
        if (statement.NetProfit >= 0)
        {
            return null;
        }

        var alert = ProfitAlert.ForInvoice(op, statement.NetSales, statement.NetProfit, ProfitComponents.LossReasons(statement), now);
        db.Alerts.Add(alert);
        return alert;
    }

    /// <summary>المرتجع: يُعكس بمعاملات يوم الفاتورة الأصلية (العمولة بنسبتها يومها).</summary>
    public async Task PostReturnAsync(ReturnPostedEvent e, CancellationToken cancellationToken)
    {
        if (await PostedAsync(PostingKinds.Return, e.ReturnId, cancellationToken))
        {
            return;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var invoiceDate = await Ledger.Where(x => x.Source == ProfitSource.Invoice && x.SourceId == e.InvoiceId)
            .Select(x => (DateOnly?)x.Date).FirstOrDefaultAsync(cancellationToken);
        var p = await parameters.ForAsync(e.CompanyId, invoiceDate ?? e.Date, cancellationToken);
        var territory = (await customers.GetTerritoriesAsync([e.CustomerId], cancellationToken)).GetValueOrDefault(e.CustomerId);
        var op = new OperationRef(
            e.CompanyId, e.BranchId, e.TeamId, e.RepId, e.RepName, e.CustomerId, e.CustomerName, territory,
            e.Date, ProfitSource.Return, e.ReturnId, e.Number, null);
        db.Entries.AddRange(ProfitEngine.ForReturn(e, p).Select(d => ProfitEntry.Create(op, d, now)));
        db.Postings.Add(ProfitPosting.Of(PostingKinds.Return, e.ReturnId, now));
    }

    /// <summary>
    /// الإشعار الدائن (UC-13): يُخفَّض صافي مبيعات الفاتورة بقيمته بلا ضريبة موزعاً على أسطرها، وتُعكس عمولته بنسبة يوم الفاتورة.
    /// عملية مستقلة برقمها وتاريخها، فتظهر في فترتها وتنعكس على مندوب الفاتورة وعميلها وأصنافها. false إن لم تُحتسب الفاتورة بعد.
    /// </summary>
    public async Task<bool> PostCreditNoteAsync(CreditNoteIssuedEvent e, CancellationToken cancellationToken)
    {
        if (await PostedAsync(PostingKinds.CreditNote, e.CreditNoteId, cancellationToken))
        {
            return true;
        }

        static bool Sale(ProfitEntry x) => x.Component is ProfitComponent.GrossSales or ProfitComponent.Discount && x.ProductId != null;
        var saved = await Ledger
            .Where(x => x.Source == ProfitSource.Invoice && x.SourceId == e.InvoiceId
                        && (x.Component == ProfitComponent.GrossSales || x.Component == ProfitComponent.Discount) && x.ProductId != null)
            .ToListAsync(cancellationToken);
        var lines = saved.Concat(db.Entries.Local.Where(x => x.Source == ProfitSource.Invoice && x.SourceId == e.InvoiceId && Sale(x))).DistinctBy(x => x.Id)
            .GroupBy(x => x.ProductId)
            .Select(g => (First: g.First(), Net: g.Sum(x => x.Amount)))
            .Where(l => l.Net > 0)
            .ToList();
        if (lines.Count == 0)
        {
            return false;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var p = await parameters.ForAsync(e.CompanyId, lines[0].First.Date, cancellationToken);
        var pct = p[CostKeys.Commission];
        var parts = ProfitEngine.Allocate(lines.Select(l => l.Net).ToList(), e.NetAmount);
        var basis = $"إشعار دائن {e.Number} على {e.InvoiceNumber}: {e.Reason}";
        for (var i = 0; i < lines.Count; i++)
        {
            var (first, _) = lines[i];
            var op = OperationRef.Of(first) with { Source = ProfitSource.CreditNote, SourceId = e.CreditNoteId, SourceNumber = e.Number, Date = e.Date, VisitId = null, TripId = null };
            db.Entries.Add(ProfitEntry.Create(op, new EntryDraft(ProfitComponent.Discount, -parts[i], first.ProductId, first.ProductName, first.Category, 0, basis), now));
            if (pct > 0)
            {
                db.Entries.Add(ProfitEntry.Create(op, new EntryDraft(
                    ProfitComponent.Commission, Math.Round(parts[i] * pct / 100, 2), first.ProductId, first.ProductName, first.Category, 0,
                    $"عكس العمولة عن الإشعار الدائن ({N(pct)}%)", p.Ref(CostKeys.Commission)), now));
            }
        }

        db.Postings.Add(ProfitPosting.Of(PostingKinds.CreditNote, e.CreditNoteId, now));
        return true;
    }

    /// <summary>
    /// إقفال الرحلة: تكاليف اليوم الفعلية توزَّع بالتساوي على محطاته (الزيارات، وكل فاتورة بلا زيارة)،
    /// ووقت المندوب بمدة كل زيارة. حصة المحطة تُحمَّل على فواتيرها بنسبة صافي أسطرها ويُعكس تقديرها،
    /// والزيارة بلا بيع تبقى تكلفة على عميلها (تكلفة خدمة بلا إيراد)، ورحلة بلا محطات تُحمَّل على المندوب.
    /// </summary>
    public async Task PostTripAsync(TripClosedEvent e, CancellationToken cancellationToken)
    {
        if (await PostedAsync(PostingKinds.Trip, e.TripId, cancellationToken))
        {
            return;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var p = await parameters.ForAsync(e.CompanyId, e.Date, cancellationToken);
        var costs = ProfitEngine.ForTrip(e.DistanceKm, p);

        // فواتير اليوم في الدفتر: المرتبطة بالرحلة، وفواتير المندوب في يومها بلا رحلة (المستوردة من النظام السابق)
        static bool OfTrip(ProfitEntry x, TripClosedEvent t) =>
            x.Source == ProfitSource.Invoice && (x.TripId == t.TripId || (x.TripId == null && x.RepId == t.RepId && x.Date == t.Date));
        var dayClosed = await PostedAsync(PostingKinds.Day, PostingKinds.DayKey(e.RepId, e.Date), cancellationToken);
        var saved = await Ledger
            .Where(x => x.Source == ProfitSource.Invoice && (x.TripId == e.TripId || (!dayClosed && x.TripId == null && x.RepId == e.RepId && x.Date == e.Date)))
            .ToListAsync(cancellationToken);
        var sales = saved.Concat(db.Entries.Local.Where(x => OfTrip(x, e) && (x.TripId == e.TripId || !dayClosed))).DistinctBy(x => x.Id).ToList();
        var invoices = sales.GroupBy(x => x.SourceId).ToDictionary(g => g.Key, g => g.ToList());

        var visitIds = e.Visits.Select(v => v.VisitId).ToHashSet();
        var stops = e.Visits
            .Select(v => new Stop(v, invoices.Values.Where(i => i[0].VisitId == v.VisitId).ToList(), v.DurationMinutes))
            .Concat(invoices.Values
                .Where(i => i[0].VisitId is not { } vid || !visitIds.Contains(vid))
                .Select(i => new Stop(null, [i], (int)p[CostKeys.EstimatedVisitMinutes])))
            .ToList();

        var territories = await customers.GetTerritoriesAsync(e.Visits.Select(v => v.CustomerId).Distinct().ToList(), cancellationToken);
        var refsTrip = p.Ref([CostKeys.FuelPrice, CostKeys.FuelConsumption, CostKeys.Depreciation, CostKeys.RepMonthlyFixed, CostKeys.WorkDays, .. ProfitEngine.HierarchyKeys]);

        if (stops.Count == 0)
        {
            // رحلة بلا زيارات ولا مبيعات: تكلفة يوم كاملة على المندوب
            var op = new OperationRef(
                e.CompanyId, e.BranchId, e.TeamId, e.RepId, e.RepName, null, null, null,
                e.Date, ProfitSource.Trip, e.TripId, $"رحلة {e.Date:yyyy-MM-dd}", null, e.TripId);
            foreach (var (component, amount, basis) in TripComponents(costs))
            {
                db.Entries.Add(ProfitEntry.Create(op, new EntryDraft(component, -amount, Basis: basis + " (رحلة بلا زيارات)", ParameterRefs: refsTrip), now));
            }
        }
        else
        {
            var n = stops.Count;
            var fuel = ProfitEngine.Allocate(Enumerable.Repeat(1m, n).ToList(), costs.Fuel);
            var dep = ProfitEngine.Allocate(Enumerable.Repeat(1m, n).ToList(), costs.Depreciation);
            var fixedDay = ProfitEngine.Allocate(Enumerable.Repeat(1m, n).ToList(), costs.Fixed);
            var hierarchy = costs.Hierarchy.Select(h => (h.Component, h.Basis, Parts: ProfitEngine.Allocate(Enumerable.Repeat(1m, n).ToList(), h.Amount))).ToList();
            for (var i = 0; i < n; i++)
            {
                var stop = stops[i];
                var share = $" ÷ {n} محطة";
                var components = new List<StopCost>
                {
                    new(ProfitComponent.Fuel, At(fuel, i), costs.FuelBasis + share, refsTrip),
                    new(ProfitComponent.Depreciation, At(dep, i), costs.DepreciationBasis + share, refsTrip),
                    new(ProfitComponent.FixedCost, At(fixedDay, i), costs.FixedBasis + share, refsTrip),

                    // مدة الزيارة الفعلية (محدودة بالحد المعقول)؛ والفاتورة بلا زيارة مسجلة تأخذ متوسط مدة الزيارة (تقديراً معلَّماً)
                    TimeOf(stop, p),
                };
                components.AddRange(hierarchy.Select(h => new StopCost(h.Component, At(h.Parts, i), h.Basis + share, refsTrip)));

                if (stop.Invoices.Count > 0)
                {
                    PostStopOnInvoices(stop, components, now);
                }
                else
                {
                    var v = stop.Visit!;
                    var op = new OperationRef(
                        e.CompanyId, e.BranchId, e.TeamId, e.RepId, e.RepName, v.CustomerId, v.CustomerName, territories.GetValueOrDefault(v.CustomerId),
                        e.Date, ProfitSource.Visit, v.VisitId, "زيارة بلا بيع", v.VisitId, e.TripId);
                    foreach (var c in components.Where(c => c.Amount != 0))
                    {
                        db.Entries.Add(ProfitEntry.Create(op, new EntryDraft(c.Component, -c.Amount, Basis: c.Basis, ParameterRefs: c.Refs, IsEstimate: c.IsEstimate), now));
                    }
                }
            }
        }

        db.Postings.Add(ProfitPosting.Of(PostingKinds.Trip, e.TripId, now));
    }

    /// <summary>
    /// إقفال يوم مبيعات بلا رحلة مسجلة (فواتير مستوردة من النظام السابق): التكلفة الثابتة والهيكلية تكلفة يوم عمل كاملة
    /// (الراتب يُدفع عن اليوم مهما قلّت فواتيره) توزَّع على فواتير اليوم بالتساوي، والوقود والإهلاك والوقت بمتوسطاتها
    /// معلّمة تقديراً لغياب التتبع. يحل محل تقدير لحظة البيع الذي افترض عدد زيارات ثابتاً لليوم.
    /// </summary>
    public async Task<bool> PostDayAsync(Guid companyId, Guid repId, DateOnly date, CancellationToken cancellationToken)
    {
        var key = PostingKinds.DayKey(repId, date);
        if (await PostedAsync(PostingKinds.Day, key, cancellationToken))
        {
            return false;
        }

        var sales = await Ledger
            .Where(x => x.CompanyId == companyId && x.Source == ProfitSource.Invoice && x.TripId == null && x.RepId == repId && x.Date == date)
            .ToListAsync(cancellationToken);
        var invoices = sales.GroupBy(x => x.SourceId).Select(g => g.ToList()).ToList();
        if (invoices.Count == 0)
        {
            return false;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var p = await parameters.ForAsync(companyId, date, cancellationToken);
        var n = invoices.Count;
        var days = Math.Max(1, p[CostKeys.WorkDays]);
        var equal = Enumerable.Repeat(1m, n).ToList();
        var fixedParts = ProfitEngine.Allocate(equal, p[CostKeys.RepMonthlyFixed] / days);
        var hierarchy = ProfitEngine.HierarchyDay(p).Select(h => (h.Component, h.Basis, Parts: ProfitEngine.Allocate(equal, h.Amount))).ToList();
        var refsDay = p.Ref([CostKeys.RepMonthlyFixed, CostKeys.WorkDays, .. ProfitEngine.HierarchyKeys]);
        var refsVariable = p.Ref(CostKeys.EstimatedVisitKm, CostKeys.EstimatedVisitMinutes, CostKeys.FuelPrice, CostKeys.FuelConsumption, CostKeys.Depreciation, CostKeys.HourCost);
        var variable = ProfitEngine.UntrackedStop(p);

        for (var i = 0; i < n; i++)
        {
            var components = new List<StopCost>
            {
                new(ProfitComponent.FixedCost, At(fixedParts, i), $"{N(p[CostKeys.RepMonthlyFixed])} شهرياً ÷ {N(days)} يوم عمل ÷ {n} فاتورة في اليوم", refsDay),
            };
            components.AddRange(hierarchy.Select(h => new StopCost(h.Component, At(h.Parts, i), $"{h.Basis} ÷ {n} فاتورة في اليوم", refsDay)));
            components.AddRange(variable.Select(v => new StopCost(v.Component, v.Amount, v.Basis, refsVariable, true)));
            PostStopOnInvoices(new Stop(null, [invoices[i]], 0), components, now, "عكس التقدير بعد إقفال اليوم: حلّت محله تكلفة اليوم");
        }

        db.Postings.Add(ProfitPosting.Of(PostingKinds.Day, key, now));
        return true;
    }

    /// <summary>حصة المحطة على فواتيرها بنسبة صافي كل سطر، وعكس صافي التقدير الذي سبق تحميله لحظة البيع.</summary>
    private void PostStopOnInvoices(Stop stop, List<StopCost> components, DateTime now, string reversalBasis = "عكس التقدير بعد إقفال الرحلة: حلّت محله التكلفة الفعلية")
    {
        var lines = stop.Invoices
            .SelectMany(invoice => invoice
                .Where(x => x.Component is ProfitComponent.GrossSales or ProfitComponent.Discount && x.ProductId != null)
                .GroupBy(x => x.ProductId)
                .Select(g => (Op: OperationRef.Of(invoice[0]), First: g.First(), Net: g.Sum(x => x.Amount))))
            .ToList();
        if (lines.Count == 0)
        {
            return;
        }

        var weights = lines.Select(l => l.Net).ToList();
        foreach (var c in components.Where(c => c.Amount != 0))
        {
            var parts = ProfitEngine.Allocate(weights, c.Amount);
            for (var j = 0; j < lines.Count; j++)
            {
                var l = lines[j];
                db.Entries.Add(ProfitEntry.Create(l.Op, new EntryDraft(c.Component, -parts[j], l.First.ProductId, l.First.ProductName, l.First.Category, 0, c.Basis, c.Refs, c.IsEstimate), now));
            }
        }

        // صافي التقدير القائم لكل سطر يُعكس مرة واحدة (لا يُعكس ما عُكس قبلاً)
        var open = stop.Invoices.SelectMany(i => i)
            .Where(x => x.Component == ProfitComponent.FieldEstimate)
            .GroupBy(x => new { x.SourceId, x.ProductId })
            .Select(g => (First: g.First(), Net: g.Sum(x => x.Amount)))
            .Where(x => x.Net != 0);
        foreach (var (first, net) in open)
        {
            db.Entries.Add(ProfitEntry.Create(OperationRef.Of(first), new EntryDraft(
                ProfitComponent.FieldEstimate, -net, first.ProductId, first.ProductName, first.Category, 0, reversalBasis, first.ParameterRefs, IsEstimate: true), now));
        }
    }

    private static StopCost TimeOf(Stop stop, ParameterSet p)
    {
        var (minutes, capped) = ProfitEngine.BillableMinutes(stop.Minutes, p);
        var note = stop.Visit is null ? " (متوسط تقديري)" : capped ? $" (الفعلية {stop.Minutes} دقيقة تجاوزت الحد المعقول للزيارة)" : string.Empty;
        return new StopCost(
            ProfitComponent.TimeCost, ProfitEngine.TimeCost(minutes, p), $"{minutes} دقيقة{note} × {N(p[CostKeys.HourCost])} للساعة",
            p.Ref(CostKeys.HourCost, CostKeys.MaxVisitMinutes), stop.Visit is null);
    }

    private static IEnumerable<(ProfitComponent, decimal, string)> TripComponents(ProfitEngine.TripCosts c)
    {
        yield return (ProfitComponent.Fuel, c.Fuel, c.FuelBasis);
        yield return (ProfitComponent.Depreciation, c.Depreciation, c.DepreciationBasis);
        yield return (ProfitComponent.FixedCost, c.Fixed, c.FixedBasis);
        foreach (var h in c.Hierarchy)
        {
            yield return h;
        }
    }

    private static decimal At(decimal[] parts, int i) => parts.Length == 0 ? 0 : parts[i];

    private static string N(decimal v) => v.ToString("#,0.##", CultureInfo.InvariantCulture);

    private async Task<bool> PostedAsync(string kind, Guid sourceId, CancellationToken cancellationToken) =>
        db.Postings.Local.Any(x => x.Kind == kind && x.SourceId == sourceId)
        || await db.Postings.AnyAsync(x => x.Kind == kind && x.SourceId == sourceId, cancellationToken);

    private async Task<bool> HasVisitEstimateAsync(Guid visitId, CancellationToken cancellationToken) =>
        db.Entries.Local.Any(x => x.VisitId == visitId && x.Component == ProfitComponent.FieldEstimate)
        || await Ledger.AnyAsync(x => x.VisitId == visitId && x.Component == ProfitComponent.FieldEstimate, cancellationToken);

    private sealed record Stop(VisitFact? Visit, IReadOnlyList<List<ProfitEntry>> Invoices, int Minutes);

    private sealed record StopCost(ProfitComponent Component, decimal Amount, string Basis, string? Refs, bool IsEstimate = false);
}

/// <summary>
/// إقفال الأيام المفتوحة (مهمة ليلية وجزء من الاحتساب الأولي): كل يوم سابق فيه فواتير بلا رحلة ما زال تقديرها قائماً
/// يُقفل بتكلفة يومه، فلا يبقى في التقارير تقدير لحظي بعد مرور اليوم.
/// </summary>
public sealed class ProfitDayCloser(IProfitabilityDbContext db, ProfitPoster poster, TimeProvider time)
{
    public Task<int> CloseOpenDaysAsync(CancellationToken cancellationToken) => CloseOpenDaysAsync(() => db.SaveChangesAsync(cancellationToken), cancellationToken);

    public async Task<int> CloseOpenDaysAsync(Func<Task> flush, CancellationToken cancellationToken)
    {
        var today = ProfitClock.Today(time);
        var days = await db.Entries.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(x => x.Source == ProfitSource.Invoice && x.RepId != null && x.TripId == null && x.Date < today && x.Component == ProfitComponent.FieldEstimate)
            .GroupBy(x => new { x.CompanyId, x.RepId, x.Date })
            .Where(g => g.Sum(x => x.Amount) != 0)
            .Select(g => g.Key)
            .ToListAsync(cancellationToken);

        var closed = 0;
        foreach (var day in days.OrderBy(d => d.Date))
        {
            if (await poster.PostDayAsync(day.CompanyId, day.RepId!.Value, day.Date, cancellationToken) && ++closed % 50 == 0)
            {
                await flush();
            }
        }

        await flush();
        return closed;
    }
}

/// <summary>
/// المهمة الليلية لتكلفة التأخر: لكل شركة تُحمَّل ديونها المتأخرة (فواتير المناديب وطلبيات الشركاء) تكلفة يومها.
/// </summary>
public sealed class CreditAgingJob(
    IProfitabilityDbContext db, ChannelPoster channel, ISalesDirectory sales, IDistributionDirectory distribution, IOrganizationDirectory organization, TimeProvider time)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var today = ProfitClock.Today(time);
        foreach (var company in await organization.GetCompanyIdsAsync(cancellationToken))
        {
            var open = (await sales.GetOpenCreditDocumentsAsync(company, cancellationToken))
                .Concat(await distribution.GetOpenCreditDocumentsAsync(company, cancellationToken)).ToList();
            await channel.AccrueOverdueAsync(company, open, today, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}

/// <summary>
/// إنذار الخسارة الفوري (FR-30، BR-18): كل من مُنح «استقبال إنذارات الخسارة» ويغطي نطاقه الفاتورة يُشعَر لحظة ترحيلها خاسرة،
/// والإشعار يفتح تفصيل ربحية الفاتورة بنقرة.
/// </summary>
public sealed class ProfitAlertNotifier(IUserDirectory users, INotifier notifier)
{
    public async Task NotifyAsync(ProfitAlert alert, CancellationToken cancellationToken)
    {
        var company = await users.GetCompanyUsersAsync(alert.CompanyId, cancellationToken);
        // بالصلاحية لا باسم الدور: من مُنح «استقبال إنذارات الخسارة» ويغطي نطاقه الفاتورة (فرعها أو فريقها أو الشركة)
        var recipients = company
            .Where(u => u.Has(Permissions.Profitability.AlertsReceive) && u.Covers(alert.BranchId, alert.TeamId, alert.RepId ?? Guid.Empty))
            .Select(u => u.Id)
            .ToList();
        if (recipients.Count == 0)
        {
            return;
        }

        static string N(decimal v) => Math.Round(v).ToString("#,0", CultureInfo.InvariantCulture);
        await notifier.NotifyAsync(
            recipients,
            new NotificationMessage(
                "profit.loss",
                $"{(alert.RepId is null ? "طلبية شريك خاسرة" : "فاتورة خاسرة")} {alert.InvoiceNumber}",
                $"{alert.RepName} ← {alert.CustomerName}: صافي الربح {N(alert.NetProfit)} من مبيعات {N(alert.NetSales)}. {alert.Reasons}",
                NotificationLevel.Critical,
                "profit.operation",
                new Dictionary<string, string> { ["id"] = alert.InvoiceId.ToString() }),
            cancellationToken);
    }
}

// ---------------------------------------------------------------------------
// معالجات الأحداث: تُستدعى من الـ Outbox في الخلفية بعد نجاح ترحيل العملية، فلا يتأخر رد المندوب (NFR-02).
// ---------------------------------------------------------------------------

internal sealed class InvoicePostedProfitHandler(ProfitPoster poster, IProfitabilityDbContext db, ProfitAlertNotifier alerts)
    : IDomainEventHandler<InvoicePostedEvent>
{
    public async Task Handle(InvoicePostedEvent domainEvent, CancellationToken cancellationToken)
    {
        var alert = await poster.PostInvoiceAsync(domainEvent, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        if (alert is not null)
        {
            await alerts.NotifyAsync(alert, cancellationToken);
        }
    }
}

internal sealed class ReturnPostedProfitHandler(ProfitPoster poster, IProfitabilityDbContext db) : IDomainEventHandler<ReturnPostedEvent>
{
    public async Task Handle(ReturnPostedEvent domainEvent, CancellationToken cancellationToken)
    {
        await poster.PostReturnAsync(domainEvent, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }
}

internal sealed class CreditNoteProfitHandler(ProfitPoster poster, IProfitabilityDbContext db) : IDomainEventHandler<CreditNoteIssuedEvent>
{
    public async Task Handle(CreditNoteIssuedEvent domainEvent, CancellationToken cancellationToken)
    {
        // الفاتورة لم تُحتسب بعد (حدثها في الطابور نفسه): فشل مؤقت يعيد الـ Outbox محاولته
        if (!await poster.PostCreditNoteAsync(domainEvent, cancellationToken))
        {
            throw new InvalidOperationException($"فاتورة الإشعار الدائن {domainEvent.Number} لم تُحتسب ربحيتها بعد؛ ستُعاد المحاولة.");
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}

internal sealed class TripClosedProfitHandler(ProfitPoster poster, IProfitabilityDbContext db) : IDomainEventHandler<TripClosedEvent>
{
    public async Task Handle(TripClosedEvent domainEvent, CancellationToken cancellationToken)
    {
        await poster.PostTripAsync(domainEvent, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>
/// الاحتساب الأولي للتاريخ: يمرر الفواتير والمرتجعات والرحلات المقفلة السابقة على المحرك نفسه بترتيبها
/// (الفواتير قبل الرحلات التي تعكس تقديرها). يتخطى ما عولج، فيمكن تشغيله أكثر من مرة بأمان.
/// </summary>
public sealed class ProfitBackfill(
    ProfitPoster poster, ChannelPoster channel, ProfitDayCloser days, ISalesDirectory sales, IFieldDirectory field, IDistributionDirectory distribution, TimeProvider time)
{
    // flush: يُستدعى كل دفعة ليحفظ ويفرغ المتتبع (يقدّمه المستدعي لأنه يملك الـ DbContext)
    public async Task<int> RunAsync(Guid companyId, Func<Task> flush, CancellationToken cancellationToken)
    {
        const int Batch = 150;
        var processed = 0;

        async Task Step()
        {
            if (++processed % Batch == 0)
            {
                await flush();
            }
        }

        foreach (var invoice in await sales.GetPostedInvoiceFactsAsync(companyId, cancellationToken))
        {
            await poster.PostInvoiceAsync(invoice, cancellationToken);
            await Step();
        }

        await flush();
        foreach (var ret in await sales.GetPostedReturnFactsAsync(companyId, cancellationToken))
        {
            await poster.PostReturnAsync(ret, cancellationToken);
            await Step();
        }

        // قناة الشركاء: الطلبيات قبل مرتجعاتها وشحناتها، ثم الحملات
        var facts = await distribution.GetFactsAsync(companyId, cancellationToken);
        await flush();
        foreach (var order in facts.Orders)
        {
            await channel.PostOrderAsync(order, cancellationToken);
            await Step();
        }

        await flush();
        foreach (var ret in facts.Returns)
        {
            await channel.PostReturnAsync(ret, cancellationToken);
            await Step();
        }

        await flush();
        foreach (var shipment in facts.Shipments)
        {
            await channel.PostShipmentAsync(shipment, cancellationToken);
            await Step();
        }

        foreach (var promotion in facts.Promotions)
        {
            await channel.PostPromotionAsync(promotion, cancellationToken);
            await Step();
        }

        // التحصيل بعد مستنداته: تكلفة الائتمان الفعلية بمدة الدين الحقيقية (FR-24)
        await flush();
        foreach (var collection in (await sales.GetCollectionFactsAsync(companyId, cancellationToken)).Concat(facts.Collections).OrderBy(c => c.Date))
        {
            await channel.PostCollectionAsync(collection, cancellationToken);
            await Step();
        }

        await flush();
        foreach (var trip in await field.GetClosedTripFactsAsync(companyId, cancellationToken))
        {
            await poster.PostTripAsync(trip, cancellationToken);
            await Step();
        }

        await flush();
        processed += await days.CloseOpenDaysAsync(flush, cancellationToken);

        // تكلفة حمل الديون المتأخرة حتى اليوم (بعد التحصيلات التي صححت ما سُدّد)
        var open = (await sales.GetOpenCreditDocumentsAsync(companyId, cancellationToken))
            .Concat(await distribution.GetOpenCreditDocumentsAsync(companyId, cancellationToken)).ToList();
        processed += await channel.AccrueOverdueAsync(companyId, open, ProfitClock.Today(time), cancellationToken);
        await flush();
        return processed;
    }
}
