using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Profitability.Application.Abstractions;
using SmartRep.Profitability.Application.Costs;
using SmartRep.Profitability.Application.Engine;
using SmartRep.Profitability.Domain.Analysis;
using SmartRep.Profitability.Domain.Costs;
using SmartRep.Profitability.Domain.Forecasting;
using SmartRep.Profitability.Domain.Ledger;
using SmartRep.SharedKernel.Policies;

namespace SmartRep.Profitability.Application.Forecasting;

public sealed record ForecastRunSummary(DateTime RunAtUtc, int Centers, int AtRisk, int Declining, int Insufficient, int Alerts, int NewRecommendations);

/// <summary>
/// محرك التنبؤ والتوصيات (UC-34 ثم UC-35): يقرأ دفتر الربحية للشركة كلها (يعمل في الخلفية بلا مستخدم، أو بطلب
/// المخوَّل)، فيبني لكل مركز ربحية سلسلة أسبوعية في فترة التحليل، ويقيّمها بـ <see cref="Forecaster"/>، ويحفظ
/// النتيجة، ويُنذر بمن يتجه للخسارة، ويمرر المتراجع لمحرك التوصيات فيقترح إجراءً بمعطيات حقيقية وأثر متوقع.
/// </summary>
public sealed class ForecastRunner(
    IProfitabilityDbContext db, IPolicyProvider policies, ISalesDirectory sales, IUserDirectory users, INotifier notifier,
    ParameterResolver parameters, TimeProvider time)
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record CenterKey(string Kind, Guid Id);

    /// <summary>تشغيل دوري لكل الشركات (مهمة Hangfire).</summary>
    public async Task RunAllAsync(CancellationToken cancellationToken)
    {
        var companies = await db.Entries.IgnoreQueryFilters([QueryFilters.DataScope]).Select(e => e.CompanyId).Distinct().ToListAsync(cancellationToken);
        foreach (var company in companies)
        {
            await RunAsync(company, cancellationToken);
        }
    }

    public async Task<ForecastRunSummary?> RunAsync(Guid companyId, CancellationToken cancellationToken)
    {
        // تشغيل واحد في كل مرة: التشغيل الدوري وطلب «حلّل الآن» لا يتداخلان فيكرران التوصيات
        if (!await Gate.WaitAsync(TimeSpan.FromSeconds(1), cancellationToken))
        {
            return null;
        }

        try
        {
            return await RunCoreAsync(companyId, cancellationToken);
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task<ForecastRunSummary> RunCoreAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var today = ProfitClock.Today(time);
        var analysisDays = await policies.GetIntAsync(PolicyKeys.ForecastAnalysisDays, 60, cancellationToken);
        var horizonDays = await policies.GetIntAsync(PolicyKeys.ForecastHorizonDays, 30, cancellationToken);
        var weekCount = Math.Max(Forecaster.MinWeeks, analysisDays / 7);
        var ledger = db.Entries.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking().Where(e => e.CompanyId == companyId);

        // UC-34 الخطوة 2 (كفاية البيانات): تنتهي فترة كل قناة عند آخر يوم بنشاط اعتيادي فيها (مبيعات لا تقل عن خُمس
        // الوسيط اليومي للقناة)، فلا يُقرأ تأخر مزامنة أو عطلة — أيام تكاليف ثابتة بلا مبيعات مرحّلة بعد — انهياراً في
        // الاتجاه. لكل قناة نهايتها: تأخر بيانات الشركاء لا يؤخر تحليل المناديب، والعكس.
        var yesterday = today.AddDays(-1);
        var scan = yesterday.AddDays(-(weekCount * 7 * 3 / 2));
        var daily = await ledger.Where(e => e.Date >= scan && e.Date <= yesterday && e.Component == ProfitComponent.GrossSales)
            .GroupBy(e => new { Direct = e.Channel == Channels.Direct, e.Date }).Select(g => new { g.Key.Direct, g.Key.Date, Sales = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);
        DateOnly EndOf(bool direct)
        {
            var days = daily.Where(d => d.Direct == direct && d.Sales > 0).ToList();
            if (days.Count == 0)
            {
                return yesterday;
            }

            var sorted = days.Select(d => d.Sales).OrderBy(x => x).ToList();
            var median = sorted[sorted.Count / 2];
            return days.Where(d => d.Sales >= median * 0.2m).Max(d => d.Date);
        }

        var windows = new Dictionary<bool, (DateOnly From, DateOnly To)>();
        foreach (var direct in new[] { true, false })
        {
            var end = EndOf(direct);
            windows[direct] = (end.AddDays(-(weekCount * 7) + 1), end);
        }

        var from = windows.Values.Min(w => w.From);
        var to = windows.Values.Max(w => w.To);

        var rows = await ledger.Where(e => e.Date >= from && e.Date <= to && (e.RepId != null || e.PartnerId != null))
            .GroupBy(e => new { e.Channel, e.RepId, e.PartnerId, e.Date, e.Component })
            .Select(g => new { g.Key.Channel, g.Key.RepId, g.Key.PartnerId, g.Key.Date, g.Key.Component, Amount = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);
        var identities = await ledger.Where(e => e.Date >= from && e.Date <= to && (e.RepId != null || e.PartnerId != null))
            .GroupBy(e => new { e.Channel, e.RepId, e.PartnerId, e.RepName, e.PartnerName, e.BranchId, e.TeamId })
            .Select(g => new { g.Key.Channel, g.Key.RepId, g.Key.PartnerId, g.Key.RepName, g.Key.PartnerName, g.Key.BranchId, g.Key.TeamId, Last = g.Max(x => x.Date) })
            .ToListAsync(cancellationToken);
        var firsts = await ledger.Where(e => e.RepId != null || e.PartnerId != null)
            .GroupBy(e => new { e.Channel, e.RepId, e.PartnerId })
            .Select(g => new { g.Key.Channel, g.Key.RepId, g.Key.PartnerId, First = g.Min(x => x.Date) })
            .ToListAsync(cancellationToken);

        CenterKey KeyOf(string channel, Guid? rep, Guid? partner) =>
            channel == Channels.Direct ? new CenterKey(Channels.Direct, rep ?? Guid.Empty) : new CenterKey(channel, partner ?? Guid.Empty);

        var previous = await db.Forecasts.IgnoreQueryFilters([QueryFilters.DataScope]).Where(f => f.CompanyId == companyId && f.IsLatest).ToListAsync(cancellationToken);
        foreach (var p in previous)
        {
            p.Supersede();
        }

        var created = new List<ProfitForecast>();
        foreach (var center in rows.GroupBy(r => KeyOf(r.Channel, r.RepId, r.PartnerId)).Where(g => g.Key.Id != Guid.Empty))
        {
            var identity = identities.Where(i => KeyOf(i.Channel, i.RepId, i.PartnerId) == center.Key).OrderByDescending(i => i.Last).First();
            var first = firsts.Where(f => KeyOf(f.Channel, f.RepId, f.PartnerId) == center.Key).Min(f => f.First);
            var (cFrom, cTo) = windows[center.Key.Kind == Channels.Direct];
            var weeks = Enumerable.Range(0, weekCount).Select(w =>
            {
                var start = cFrom.AddDays(w * 7);
                var s = ProfitStatement.From(center.Where(r => r.Date >= start && r.Date < start.AddDays(7)).Select(r => (r.Component, r.Amount)));
                return new PeriodFigures(start, s.GrossSales, s.NetSales, s.GrossProfit, s.CostToServe + s.CreditCost, -s.CreditCost, -s.Returns, s.NetProfit,
                    -(s.Fuel + s.Depreciation + s.TimeCost + s.FieldEstimate));
            }).ToList();

            var outcome = Forecaster.Assess(weeks, horizonDays, first <= cFrom);
            var name = (center.Key.Kind == Channels.Direct ? identity.RepName : identity.PartnerName) ?? "—";
            var series = JsonSerializer.Serialize(weeks.Select(w => new { week = w.Start, w.NetSales, w.NetProfit }), Json);
            var forecast = ProfitForecast.Create(
                companyId, identity.BranchId, center.Key.Kind == Channels.Direct ? identity.TeamId : null, center.Key.Kind, center.Key.Id, name, cFrom, cTo, horizonDays,
                outcome, series, JsonSerializer.Serialize(outcome.Indicators, Json), now);
            db.Forecasts.Add(forecast);
            created.Add(forecast);
        }

        // التوصية تتبع آخر تحليل: ما ينتظر المراجعة لطرف لم يعد متراجعاً يُغلق تلقائياً بسبب مسجّل
        var pending = await db.Recommendations.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(r => r.CompanyId == companyId && r.Status == RecommendationStatus.Proposed).ToListAsync(cancellationToken);
        foreach (var r in pending)
        {
            var latest = created.FirstOrDefault(f => f.CenterId == r.CenterId);
            if (latest is null || latest.Status is not (ForecastStatus.AtRisk or ForecastStatus.Declining))
            {
                r.Dismiss("محرك التنبؤ", $"أُغلقت تلقائياً: لم يعد الطرف متراجعاً في تحليل الفترة المنتهية {to:yyyy-MM-dd}", now);
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        var alerts = await AlertAsync(companyId, created, previous, cancellationToken);
        var recommendations = await RecommendAsync(companyId, created, today, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        return new ForecastRunSummary(
            now, created.Count, created.Count(f => f.Status == ForecastStatus.AtRisk), created.Count(f => f.Status == ForecastStatus.Declining),
            created.Count(f => f.Status == ForecastStatus.InsufficientData), alerts, recommendations);
    }

    /// <summary>UC-34 الخطوة 5: من انتقل إلى «يتجه للخسارة» يُنذَر به مدير المبيعات والمالي (بالصلاحية والنطاق)، مرة عند الانتقال.</summary>
    private async Task<int> AlertAsync(Guid companyId, List<ProfitForecast> created, List<ProfitForecast> previous, CancellationToken cancellationToken)
    {
        var fresh = created.Where(f => f.Status == ForecastStatus.AtRisk
                                       && !previous.Any(p => p.CenterId == f.CenterId && p.Status == ForecastStatus.AtRisk)).ToList();
        if (fresh.Count == 0)
        {
            return 0;
        }

        var company = await users.GetCompanyUsersAsync(companyId, cancellationToken);
        foreach (var f in fresh)
        {
            var recipients = company
                .Where(u => u.ReceivesProfitAlerts() && u.Covers(f.BranchId, f.TeamId, f.CenterKind == Channels.Direct ? f.CenterId : Guid.Empty))
                .Select(u => u.Id)
                .ToList();
            if (recipients.Count == 0)
            {
                continue;
            }

            var cause = f.Causes.Split('\n').Skip(1).FirstOrDefault() ?? f.Causes.Split('\n').FirstOrDefault() ?? string.Empty;
            await notifier.NotifyAsync(
                recipients,
                new NotificationMessage(
                    "profit.forecast", $"إنذار مبكر: {f.CenterName} يتجه للخسارة",
                    $"صافي الربح المتوقع خلال {f.HorizonDays} يوماً {N(f.ForecastNetProfit)}. {cause}",
                    NotificationLevel.Warning, "profit.forecast", new Dictionary<string, string> { ["centerId"] = f.CenterId.ToString() }),
                cancellationToken);
            f.MarkAlerted();
        }

        return fresh.Count;
    }

    /// <summary>UC-35: توصية لكل متراجع بإجراء يملكه النظام، بمعطيات من بياناته وأثر متوقع؛ لا تكرار لتوصية مفتوحة.</summary>
    private async Task<int> RecommendAsync(Guid companyId, List<ProfitForecast> created, DateOnly today, CancellationToken cancellationToken)
    {
        var candidates = created.Where(f => f.Status is ForecastStatus.AtRisk or ForecastStatus.Declining).ToList();
        if (candidates.Count == 0)
        {
            return 0;
        }

        var open = await db.Recommendations.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(r => r.CompanyId == companyId && (r.Status == RecommendationStatus.Proposed || r.Status == RecommendationStatus.Submitted))
            .Select(r => new { r.CenterId, r.Action })
            .ToListAsync(cancellationToken);
        var p = await parameters.ForAsync(companyId, today, cancellationToken);
        var rate = p[CostKeys.CapitalRate];
        IReadOnlyList<OverdueCustomer>? overdue = null;
        var count = 0;

        foreach (var f in candidates)
        {
            var partner = f.CenterKind != Channels.Direct;
            var weeks = (f.AnalysisTo.DayNumber - f.AnalysisFrom.DayNumber + 1) / 7m;
            if (RecommendationRules.ActionFor(f.PrimaryCause, partner) is not { } action || open.Any(o => o.CenterId == f.CenterId && o.Action == action))
            {
                continue;
            }

            Recommendation? recommendation = null;
            switch (action)
            {
                case RecommendationAction.CreditFreeze when partner:
                {
                    var monthlyCredit = await db.Entries.IgnoreQueryFilters([QueryFilters.DataScope])
                        .Where(e => e.CompanyId == companyId && e.PartnerId == f.CenterId && e.Date >= f.AnalysisFrom && e.Date <= f.AnalysisTo && e.Component == ProfitComponent.CreditCost)
                        .SumAsync(e => (decimal?)e.Amount, cancellationToken) ?? 0;
                    recommendation = Recommendation.Create(
                        f, action, $"تجميد البيع الآجل للشريك {f.CenterName}",
                        $"{f.Causes}\nالإجراء: تمر كل طلبيات الشريك بالاعتماد حتى ينتظم سداده، فلا يتراكم دين يموَّل بتكلفة رأس المال.",
                        -monthlyCredit / weeks * 4.33m, JsonSerializer.Serialize(new { partnerId = f.CenterId }, Json), time.GetUtcNow().UtcDateTime);
                    break;
                }

                case RecommendationAction.CreditFreeze:
                {
                    overdue ??= await sales.GetOverdueCustomersAsync(companyId, today, cancellationToken);
                    var late = overdue.Where(o => o.RepId == f.CenterId && o.OldestDue <= today.AddDays(-15)).Take(3).ToList();
                    if (late.Count == 0)
                    {
                        break;
                    }

                    var names = string.Join("، ", late.Select(c => $"{c.CustomerName} ({N(c.Overdue)} متأخر منذ {c.OldestDue:yyyy-MM-dd})"));
                    recommendation = Recommendation.Create(
                        f, action, $"تجميد البيع الآجل لـ {late.Count} من عملاء {f.CenterName}",
                        $"{f.Causes}\nالإجراء: البيع لهم نقداً فقط حتى السداد: {names}.",
                        late.Sum(c => c.Overdue) * rate / 100 * 30 / 365,
                        JsonSerializer.Serialize(new { customers = late.Select(c => new { id = c.CustomerId, name = c.CustomerName, overdue = c.Overdue }) }, Json),
                        time.GetUtcNow().UtcDateTime);
                    break;
                }

                case RecommendationAction.RouteAdjustment:
                {
                    var losing = await db.Entries.IgnoreQueryFilters([QueryFilters.DataScope])
                        .Where(e => e.CompanyId == companyId && e.RepId == f.CenterId && e.Date >= f.AnalysisFrom && e.Date <= f.AnalysisTo && e.CustomerId != null)
                        .GroupBy(e => new { e.CustomerId, e.CustomerName })
                        .Select(g => new { g.Key.CustomerId, g.Key.CustomerName, Net = g.Sum(x => x.Amount) })
                        .Where(x => x.Net < 0)
                        .OrderBy(x => x.Net)
                        .Take(5)
                        .ToListAsync(cancellationToken);
                    if (losing.Count == 0)
                    {
                        break;
                    }

                    var names = string.Join("، ", losing.Select(c => $"{c.CustomerName} ({N(c.Net)})"));
                    recommendation = Recommendation.Create(
                        f, action, $"تعديل مسار {f.CenterName}: تخفيف زيارة {losing.Count} عميل خاسر",
                        $"{f.Causes}\nالإجراء: زيارتهم كل أسبوعين بدل كل أسبوع (خطة الأسبوع القادم بدونهم مسودةً للمشرف): {names}.",
                        -losing.Sum(c => c.Net) / weeks * 4.33m * 0.5m,
                        JsonSerializer.Serialize(new { customers = losing.Select(c => new { id = c.CustomerId, name = c.CustomerName, netProfit = c.Net }) }, Json),
                        time.GetUtcNow().UtcDateTime);
                    break;
                }

                case RecommendationAction.StrategicQuota:
                    recommendation = await StrategicQuotaAsync(companyId, f, today, f.AnalysisTo, cancellationToken);
                    break;

                case RecommendationAction.TermsReview:
                    recommendation = await TermsReviewAsync(companyId, f, weeks, cancellationToken);
                    break;
            }

            if (recommendation is not null)
            {
                db.Recommendations.Add(recommendation);
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// مراجعة شروط الشريك: أعلى خصم تجاري يُبقي هامشاً صافياً 1% بعد تكاليف القناة الفعلية في الفترة
    /// (هامش القائمة − الحوافز والنقل والترويج والائتمان − 1%)، مقرّباً لأسفل لنصف نقطة.
    /// </summary>
    private async Task<Recommendation?> TermsReviewAsync(Guid companyId, ProfitForecast f, decimal weeks, CancellationToken cancellationToken)
    {
        var sums = await db.Entries.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(e => e.CompanyId == companyId && e.PartnerId == f.CenterId && e.Date >= f.AnalysisFrom && e.Date <= f.AnalysisTo)
            .GroupBy(e => e.Component).Select(g => new { g.Key, Amount = g.Sum(x => x.Amount) }).ToListAsync(cancellationToken);
        var s = ProfitStatement.From(sums.Select(x => (x.Key, x.Amount)));
        if (s.GrossSales <= 0)
        {
            return null;
        }

        var listMargin = (s.GrossSales + s.Returns + s.Cogs) / s.GrossSales;
        var current = -s.TradeDiscount / s.GrossSales;
        var channel = -(s.Incentive + s.Transport + s.Promotion + s.CreditCost) / s.GrossSales;
        var proposed = Math.Max(0, Math.Floor((listMargin - channel - 0.01m) * 200) / 200);
        if (proposed >= current - 0.0025m)
        {
            return null;
        }

        static string Pct(decimal r) => (r * 100).ToString("0.#", CultureInfo.InvariantCulture);
        var impact = (current - proposed) * s.GrossSales / weeks * 4.33m;
        return Recommendation.Create(
            f, RecommendationAction.TermsReview, $"مراجعة الخصم التجاري لـ {f.CenterName} من {Pct(current)}% إلى {Pct(proposed)}%",
            $"{f.Causes}\nهامش الأصناف بسعر القائمة {Pct(listMargin)}%، وتكاليف القناة الفعلية {Pct(channel)}% (حوافز ونقل وترويج وائتمان).\n" +
            $"الإجراء: خصم تجاري {Pct(proposed)}% بدل {Pct(current)}% يُبقي هامشاً صافياً 1% — يسري على طلبياته القادمة فقط.",
            impact, JsonSerializer.Serialize(new { partnerId = f.CenterId, currentPercent = Math.Round(current * 100, 2), proposedPercent = Math.Round(proposed * 100, 2) }, Json),
            time.GetUtcNow().UtcDateTime);
    }

    /// <summary>حصص الأصناف الاستراتيجية: هدف الشهر القادم من مبيعات آخر 4 أسابيع بنمو أعلى للفئات الأعلى هامشاً.</summary>
    private async Task<Recommendation?> StrategicQuotaAsync(Guid companyId, ProfitForecast f, DateOnly today, DateOnly to, CancellationToken cancellationToken)
    {
        var recentFrom = to.AddDays(-27);
        var ledger = db.Entries.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(e => e.CompanyId == companyId && e.Channel == Channels.Direct && e.Category != null && e.Date >= recentFrom && e.Date <= to
                        && (e.Component == ProfitComponent.GrossSales || e.Component == ProfitComponent.Discount || e.Component == ProfitComponent.ReturnedSales
                            || e.Component == ProfitComponent.Cogs || e.Component == ProfitComponent.ReturnedCogs));
        var company = await ledger.GroupBy(e => new { e.Category, e.Component }).Select(g => new { g.Key.Category, g.Key.Component, Amount = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);
        var mine = await ledger.Where(e => e.RepId == f.CenterId).GroupBy(e => new { e.Category, e.Component })
            .Select(g => new { g.Key.Category, g.Key.Component, Amount = g.Sum(x => x.Amount), Quantity = g.Sum(x => x.Quantity) })
            .ToListAsync(cancellationToken);
        if (mine.Count == 0)
        {
            return null;
        }

        var margins = company.GroupBy(c => c.Category!).ToDictionary(g => g.Key, g => SalesFigures.Of(g.Select(x => (x.Component, x.Amount))));
        var average = SalesFigures.Sum(margins.Values).Margin;
        var scale = 30m / 28m;
        var lines = mine.GroupBy(m => m.Category!).Select(g =>
        {
            var figures = SalesFigures.Of(g.Select(x => (x.Component, x.Amount)));
            var margin = margins.GetValueOrDefault(g.Key)?.Margin ?? average;
            var growth = margin >= average + 0.02m ? 1.15m : margin <= average - 0.01m ? 0.97m : 1.05m;
            var quantity = g.Where(x => x.Component == ProfitComponent.GrossSales).Sum(x => x.Quantity);
            return (Category: g.Key, Old: figures.Net * scale, New: Math.Round(figures.Net * scale * growth / 10_000) * 10_000, Quantity: Math.Round(quantity * scale * growth), Margin: margin);
        }).Where(l => l.New > 0).OrderByDescending(l => l.Margin).ToList();

        var impact = lines.Sum(l => (l.New - l.Old) * l.Margin);
        var month = new DateOnly(today.Year, today.Month, 1).AddMonths(1);
        var mix = string.Join("، ", lines.Select(l => $"{l.Category} {N(l.New)} (هامش {(l.Margin * 100).ToString("0.#", CultureInfo.InvariantCulture)}%)"));
        return Recommendation.Create(
            f, RecommendationAction.StrategicQuota, $"حصص الأصناف الاستراتيجية لـ {f.CenterName} في {month:yyyy-MM}",
            $"{f.Causes}\nالإجراء: هدف {month:yyyy-MM} مسودةً بمزيج يرفع الفئات الأعلى هامشاً 15% ويخفف الأدنى: {mix}.",
            Math.Max(0, impact),
            JsonSerializer.Serialize(new { month, mix = lines.Select(l => new { category = l.Category, amount = l.New, quantity = l.Quantity }) }, Json),
            time.GetUtcNow().UtcDateTime);
    }

    private static string N(decimal v) => Math.Round(v).ToString("#,0", CultureInfo.InvariantCulture);
}
