using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Profitability.Application.Abstractions;
using SmartRep.Profitability.Application.Costs;
using SmartRep.Profitability.Application.Reports;
using SmartRep.Profitability.Domain;
using SmartRep.Profitability.Domain.Analysis;
using SmartRep.Profitability.Domain.Costs;
using SmartRep.Profitability.Domain.Forecasting;
using SmartRep.Profitability.Domain.Ledger;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Profitability.Application.Forecasting;

// ============================================================================
// شاشات التنبؤ والتوصيات ومفاضلة القنوات (UC-34، UC-35، FR-32): قراءة آخر تنبؤ لكل مركز في النطاق، وتشغيل
// التحليل الآن، ومراجعة التوصيات (قبول ← اعتماد ← تطبيق، أو رفض بسبب)، ومقارنة تكلفة الشريك بتغطية منطقته بالمناديب.
// ============================================================================

public sealed record WeekPoint(DateOnly Week, decimal NetSales, decimal NetProfit);

public sealed record ForecastView(
    Guid Id, string CenterKind, Guid CenterId, string CenterName, Guid? TeamId, string Status, decimal PeriodNetProfit, decimal WeeklyAverage,
    decimal SlopePerWeek, decimal ForecastNetProfit, string PrimaryCause, IReadOnlyList<string> Causes, IReadOnlyList<WeekPoint> Series,
    IReadOnlyList<IndicatorTrend> Indicators, bool Alerted, int? DaysToLoss, string? Pattern);

public sealed record ForecastBoard(
    DateTime? RunAtUtc, DateOnly? AnalysisFrom, DateOnly? AnalysisTo, int AnalysisDays, int HorizonDays, IReadOnlyList<ForecastView> Centers,
    int AtRisk, int Declining, int Insufficient, decimal ForecastTotal);

public sealed record GetForecastQuery : IQuery<ForecastBoard>;

internal sealed class GetForecastHandler(IProfitabilityDbContext db, IPolicyProvider policies) : IQueryHandler<GetForecastQuery, ForecastBoard>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<ForecastBoard>> Handle(GetForecastQuery query, CancellationToken cancellationToken)
    {
        var rows = await db.Forecasts.AsNoTracking().Where(f => f.IsLatest).ToListAsync(cancellationToken);
        var views = rows
            .OrderBy(f => f.Status)
            .ThenBy(f => f.ForecastNetProfit)
            .Select(f => new ForecastView(
                f.Id, f.CenterKind, f.CenterId, f.CenterName, f.TeamId, f.Status.ToString(), f.PeriodNetProfit, f.WeeklyAverage, f.SlopePerWeek,
                f.ForecastNetProfit, f.PrimaryCause.ToString(), f.Causes.Split('\n', StringSplitOptions.RemoveEmptyEntries),
                JsonSerializer.Deserialize<List<WeekPoint>>(f.SeriesJson, Json) ?? [],
                JsonSerializer.Deserialize<List<IndicatorTrend>>(f.IndicatorsJson, Json) ?? [], f.Alerted, f.DaysToLoss, f.Pattern))
            .ToList();
        var first = rows.FirstOrDefault();
        return new ForecastBoard(
            first?.RunAtUtc, first?.AnalysisFrom, first?.AnalysisTo,
            await policies.GetIntAsync(PolicyKeys.ForecastAnalysisDays, 60, cancellationToken), await policies.GetIntAsync(PolicyKeys.ForecastHorizonDays, 30, cancellationToken),
            views, rows.Count(f => f.Status == ForecastStatus.AtRisk), rows.Count(f => f.Status == ForecastStatus.Declining),
            rows.Count(f => f.Status == ForecastStatus.InsufficientData), rows.Where(f => f.Status != ForecastStatus.InsufficientData).Sum(f => f.ForecastNetProfit));
    }
}

public sealed record RunForecastCommand : ICommand<ForecastRunSummary>;

internal sealed class RunForecastHandler(ForecastRunner runner, ICurrentUser user) : ICommandHandler<RunForecastCommand, ForecastRunSummary>
{
    public async Task<Result<ForecastRunSummary>> Handle(RunForecastCommand command, CancellationToken cancellationToken)
    {
        if (user.Scope.CompanyId is not { } company)
        {
            return ProfitabilityErrors.RecommendationNotFound;
        }

        var summary = await runner.RunAsync(company, cancellationToken);
        return summary is null ? ProfitabilityErrors.ForecastRunning : summary;
    }
}

// ---------- التوصيات ----------

public sealed record RecommendationView(
    Guid Id, string CenterKind, Guid CenterId, string CenterName, string Action, string Cause, string Title, string Rationale, decimal ExpectedMonthlyImpact,
    JsonElement Parameters, string Status, DateTime CreatedAtUtc, string? ReviewedByName, DateTime? ReviewedAtUtc, string? DismissReason,
    string? DecidedByName, DateTime? DecidedAtUtc, string? DecisionNote, string? AppliedResult);

public sealed record GetRecommendationsQuery(RecommendationStatus? Status) : IQuery<IReadOnlyList<RecommendationView>>;

internal sealed class GetRecommendationsHandler(IProfitabilityDbContext db) : IQueryHandler<GetRecommendationsQuery, IReadOnlyList<RecommendationView>>
{
    public async Task<Result<IReadOnlyList<RecommendationView>>> Handle(GetRecommendationsQuery query, CancellationToken cancellationToken)
    {
        var q = db.Recommendations.AsNoTracking();
        if (query.Status is { } status)
        {
            q = q.Where(r => r.Status == status);
        }

        var rows = await q.OrderBy(r => r.Status).ThenByDescending(r => r.ExpectedMonthlyImpact).Take(200).ToListAsync(cancellationToken);
        return rows.Select(View).ToList();
    }

    internal static RecommendationView View(Recommendation r) => new(
        r.Id, r.CenterKind, r.CenterId, r.CenterName, r.Action.ToString(), r.Cause.ToString(), r.Title, r.Rationale, r.ExpectedMonthlyImpact,
        JsonDocument.Parse(r.ParametersJson).RootElement.Clone(), r.Status.ToString(), r.CreatedAtUtc, r.ReviewedByName, r.ReviewedAtUtc, r.DismissReason,
        r.DecidedByName, r.DecidedAtUtc, r.DecisionNote, r.AppliedResult);
}

/// <summary>قبول مدير المبيعات للتوصية: تُرفع لدورة الاعتماد (UC-21) ولا تُطبَّق قبل القرار النهائي.</summary>
public sealed record AcceptRecommendationCommand(Guid Id) : ICommand;

internal sealed class AcceptRecommendationHandler(IProfitabilityDbContext db, IApprovalService approvals, ICurrentUser user, TimeProvider time)
    : ICommandHandler<AcceptRecommendationCommand>
{
    public async Task<Result> Handle(AcceptRecommendationCommand command, CancellationToken cancellationToken)
    {
        var r = await db.Recommendations.FirstOrDefaultAsync(x => x.Id == command.Id, cancellationToken);
        if (r is null)
        {
            return Result.Failure(ProfitabilityErrors.RecommendationNotFound);
        }

        var name = user.FullName ?? user.UserName ?? "مدير المبيعات";
        var submitted = r.Submit(name, time.GetUtcNow().UtcDateTime);
        if (submitted.IsFailure)
        {
            return submitted;
        }

        await db.SaveChangesAsync(cancellationToken);
        await approvals.SubmitAsync(new ApprovalSubmission(
            ApprovalTypes.Recommendation, r.Id, r.Title, r.CenterName, r.Rationale.Split('\n').LastOrDefault() ?? r.Rationale,
            r.ExpectedMonthlyImpact, r.ExpectedMonthlyImpact, r.CompanyId, r.BranchId, r.TeamId, user.UserId, name), cancellationToken);
        return Result.Success();
    }
}

public sealed record DismissRecommendationCommand(Guid Id, string Reason) : ICommand;

internal sealed class DismissRecommendationHandler(IProfitabilityDbContext db, ICurrentUser user, TimeProvider time) : ICommandHandler<DismissRecommendationCommand>
{
    public async Task<Result> Handle(DismissRecommendationCommand command, CancellationToken cancellationToken)
    {
        var r = await db.Recommendations.FirstOrDefaultAsync(x => x.Id == command.Id, cancellationToken);
        if (r is null)
        {
            return Result.Failure(ProfitabilityErrors.RecommendationNotFound);
        }

        var dismissed = r.Dismiss(user.FullName ?? user.UserName ?? "مدير المبيعات", command.Reason, time.GetUtcNow().UtcDateTime);
        if (dismissed.IsFailure)
        {
            return dismissed;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>
/// أثر الاعتماد النهائي للتوصية (UC-35 الخطوة 6): يُطبَّق الإجراء في الوحدة المعنية عبر عقدها، ويُسجَّل أثره على
/// التوصية. فشل التطبيق (كهدف شهر معتمد سلفاً) يُبقي الطلب مفتوحاً دون تسجيل القرار.
/// </summary>
public sealed class RecommendationApprovalEffect(
    IProfitabilityDbContext db, IPlanningActions planning, ICommercialControl credit, TimeProvider time) : IApprovalEffect
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Type => ApprovalTypes.Recommendation;

    public async Task<Result> ApplyAsync(ApprovalOutcome outcome, CancellationToken cancellationToken)
    {
        var r = await db.Recommendations.IgnoreQueryFilters([QueryFilters.DataScope]).FirstOrDefaultAsync(x => x.Id == outcome.SourceId, cancellationToken);
        if (r is null)
        {
            return Result.Failure(ProfitabilityErrors.RecommendationNotFound);
        }

        var now = time.GetUtcNow().UtcDateTime;
        if (outcome.Decision == ApprovalDecision.Reject)
        {
            r.MarkRejected(outcome.DecidedByName, outcome.Note, now);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }

        if (outcome.Decision == ApprovalDecision.Return)
        {
            r.ReturnForReview(outcome.DecidedByName, outcome.Note, now);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }

        var args = JsonDocument.Parse(r.ParametersJson).RootElement;
        var reason = $"توصية معتمدة: {r.Title}";
        string applied;
        switch (r.Action)
        {
            case RecommendationAction.CreditFreeze when args.TryGetProperty("partnerId", out var partner):
                if (!await credit.SetPartnerCreditHoldAsync(partner.GetGuid(), true, reason, cancellationToken))
                {
                    return Result.Failure(ProfitabilityErrors.RecommendationNotFound);
                }

                applied = $"جُمِّد ائتمان الشريك {r.CenterName}: كل طلبياته تمر بالاعتماد";
                break;

            case RecommendationAction.CreditFreeze:
            {
                var ids = args.GetProperty("customers").EnumerateArray().Select(c => c.GetProperty("id").GetGuid()).ToList();
                var count = await credit.SetCustomersCreditHoldAsync(ids, true, reason, cancellationToken);
                applied = $"جُمِّد البيع الآجل لـ {count} عميل: البيع لهم نقداً فقط";
                break;
            }

            case RecommendationAction.RouteAdjustment:
            {
                var ids = args.GetProperty("customers").EnumerateArray().Select(c => c.GetProperty("id").GetGuid()).ToList();
                var plan = await planning.ProposeRoutePlanAsync(r.CenterId, ids, "تعديل مسار بتوصية معتمدة", outcome.DecidedById, outcome.DecidedByName, cancellationToken);
                if (plan.IsFailure)
                {
                    return Result.Failure(plan.Error);
                }

                applied = $"أُنشئت خطة الأسبوع القادم مسودةً بدون {ids.Count} عميل خاسر — بانتظار رفع المشرف";
                break;
            }

            case RecommendationAction.TermsReview:
            {
                var percent = args.GetProperty("proposedPercent").GetDecimal();
                if (!await credit.SetPartnerTradeDiscountAsync(args.GetProperty("partnerId").GetGuid(), percent, cancellationToken))
                {
                    return Result.Failure(ProfitabilityErrors.RecommendationNotFound);
                }

                applied = $"عُدّل الخصم التجاري للشريك {r.CenterName} إلى {percent.ToString("0.##", CultureInfo.InvariantCulture)}% — يسري على طلبياته القادمة";
                break;
            }

            case RecommendationAction.StrategicQuota:
            {
                var month = args.GetProperty("month").GetDateTime();
                var mix = args.GetProperty("mix").Deserialize<List<ProposedMixLine>>(Json) ?? [];
                var target = await planning.ProposeTargetAsync(
                    r.CenterId, DateOnly.FromDateTime(month), mix, "حصص الأصناف الاستراتيجية بتوصية معتمدة", outcome.DecidedById, outcome.DecidedByName, cancellationToken);
                if (target.IsFailure)
                {
                    return Result.Failure(target.Error);
                }

                applied = $"أُنشئ هدف {month:yyyy-MM} مسودةً بمزيج الأصناف الاستراتيجية — بانتظار الاعتماد في شاشة الأهداف";
                break;
            }

            default:
                return Result.Failure(ProfitabilityErrors.RecommendationNotFound);
        }

        r.MarkApplied(outcome.DecidedByName, outcome.Note, applied, now);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ---------- مفاضلة القنوات (FR-32) ----------

/// <summary>بند تكلفة في أحد الخيارين، بأساس احتسابه.</summary>
public sealed record OptionLine(string Key, string Name, decimal Amount, string Basis);

/// <summary>
/// صف مفاضلة لشريك: PartnerOption تكاليفه الفعلية من الدفتر، وDirectOption تكاليف تغطية الحجم نفسه بمناديب الشركة في المنطقة
/// نفسها؛ ProfitGap = صافي ربح خيار المناديب − صافي ربح الشريك، وWinner الخيار الأربح (Direct/Partner/Even/None).
/// </summary>
public sealed record ChannelCostRow(
    Guid PartnerId, string PartnerName, string Kind, Guid? TerritoryId, string? TerritoryName, decimal GrossSales, decimal NetSales, decimal NetProfit,
    decimal PartnerCost, decimal PartnerCostPercent, decimal DirectCostPercent, decimal DirectCost, decimal Difference, decimal RepsNeeded, string Basis, string Verdict,
    decimal Cogs, IReadOnlyList<OptionLine> PartnerOption, IReadOnlyList<OptionLine> DirectOption, decimal DirectNetProfit, int RepsToHire, decimal ProfitGap, string Decision,
    string Winner);

public sealed record ChannelComparison(DateOnly From, DateOnly To, decimal DirectCostPercent, decimal RepMonthlySales, IReadOnlyList<ChannelCostRow> Rows);

public sealed record GetChannelComparisonQuery(DateOnly? From, DateOnly? To) : IQuery<ChannelComparison>;

/// <summary>
/// المفاضلة الاقتصادية بين القناتين لكل منطقة شريك، بأرقام صلبة على طاولة واحدة وبالحجم والأصناف نفسها:
/// <list type="bullet">
/// <item>خيار الشريك (فعلي من الدفتر): الخصم التجاري + الحوافز + النقل + الترويج + تمويل الائتمان والتأخر + عمولة إدارة الحساب.</item>
/// <item>خيار المناديب (تقدير): رواتب وبدلات المناديب اللازمين للحجم + حصص المشرف والمدير ودعم المنطقة + الوقود وإهلاك المركبات
/// بحسب الكيلومترات + وقت الزيارات + الائتمان + العمولة + الخصومات، بنسبها الفعلية لدى مناديب المنطقة نفسها (أو الشركة إن لم يخدمها مناديب).</item>
/// </list>
/// البضاعة وتكلفتها ومرتجعاتها واحدة في الخيارين، فالفرق في صافي الربح هو أثر القناة وحدها.
/// </summary>
internal sealed class GetChannelComparisonHandler(IProfitabilityDbContext db, IOrganizationDirectory organization, ParameterResolver parameters, ICurrentUser user, TimeProvider time)
    : IQueryHandler<GetChannelComparisonQuery, ChannelComparison>
{
    public async Task<Result<ChannelComparison>> Handle(GetChannelComparisonQuery query, CancellationToken cancellationToken)
    {
        var today = ProfitClock.Today(time);
        var (from, to) = new ProfitFilter(query.From, query.To).Period(today);
        var entries = db.Entries.AsNoTracking().Where(e => e.Date >= from && e.Date <= to);
        var rows = await entries.GroupBy(e => new { e.Channel, e.PartnerId, e.PartnerName, e.TerritoryId, e.RepId, e.Component })
            .Select(g => new { g.Key.Channel, g.Key.PartnerId, g.Key.PartnerName, g.Key.TerritoryId, g.Key.RepId, g.Key.Component, Amount = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);

        static decimal DirectCost(ProfitStatement s) => -s.Discounts + s.CostToServe;
        var direct = rows.Where(r => r.Channel == Channels.Direct).ToList();
        var directAll = ProfitStatement.From(direct.Select(r => (r.Component, r.Amount)));
        var directPercent = directAll.GrossSales == 0 ? 0 : DirectCost(directAll) / directAll.GrossSales;
        var days = to.DayNumber - from.DayNumber + 1;
        var months = days / 30m;
        var reps = direct.Where(r => r.RepId != null).Select(r => r.RepId).Distinct().Count();
        var repMonthly = reps == 0 ? 0 : directAll.NetSales / reps / days * 30;

        var p = await parameters.ForAsync(user.Scope.CompanyId ?? Guid.Empty, today, cancellationToken);
        var salary = p[CostKeys.RepMonthlyFixed];
        var hierarchy = ProfitEngine.Hierarchy(p);

        var territories = rows.Where(r => r.TerritoryId != null).Select(r => r.TerritoryId!.Value).Distinct().ToList();
        var names = territories.Count == 0 ? new Dictionary<Guid, string>() : await organization.GetNamesAsync(territories, cancellationToken);

        var result = rows.Where(r => r.Channel != Channels.Direct && r.PartnerId != null)
            .GroupBy(r => new { r.PartnerId, r.PartnerName, r.Channel })
            .Select(g =>
            {
                var s = ProfitStatement.From(g.Select(x => (x.Component, x.Amount)));
                var territory = g.Select(x => x.TerritoryId).FirstOrDefault(t => t != null);
                var local = direct.Where(d => territory != null && d.TerritoryId == territory).ToList();
                var localStatement = ProfitStatement.From(local.Select(x => (x.Component, x.Amount)));
                var useLocal = localStatement.GrossSales > 0;
                var basisStatement = useLocal ? localStatement : directAll;
                var where = useLocal ? "لدى مناديب المنطقة نفسها" : "متوسط مناديب الشركة (لا مناديب في منطقته)";

                // خيار الشريك: تكاليفه الفعلية
                var partnerOption = new List<OptionLine>
                {
                    new("trade", "الخصم التجاري", -s.TradeDiscount, "النسبة المتفق عليها × قيمة كل طلبية"),
                    new("incentive", "الحوافز الكمية", -s.Incentive, "شرائح الكمية التي بلغها كل شهر"),
                    new("transport", "النقل والشحن والتفريغ", -s.Transport, "تكلفة الشحنات الفعلية موزعة على طلبياتها"),
                    new("promotion", "الحملات واللافتات", -s.Promotion, "ميزانيات الحملات في منطقته موزعة على أيامها"),
                    new("credit", "تمويل الائتمان والتأخر", -s.CreditCost, "رأس المال المجمد في دينه بمدته الفعلية"),
                    new("commission", "عمولة إدارة الحساب", -s.Commission, "عمولات مسؤولي الحساب والإدارة للمنطقة"),
                }.Where(l => l.Amount != 0).Select(l => l with { Amount = R(l.Amount) }).ToList();

                // خيار المناديب: الحجم نفسه بتكاليف المناديب الفعلية
                var gross = s.GrossSales;
                decimal Ratio(decimal component) => basisStatement.GrossSales == 0 ? 0 : -component / basisStatement.GrossSales;
                var monthlyNet = days == 0 ? 0 : s.NetSales / days * 30;
                var needed = repMonthly == 0 ? 0 : monthlyNet / repMonthly;
                var hire = repMonthly == 0 ? 0 : Math.Max(1, (int)Math.Ceiling(needed));
                var directOption = new List<OptionLine>
                {
                    new("salaries", "رواتب وبدلات المناديب", hire * salary * months, $"{hire} مندوب × {N(salary)} شهرياً × {N1(months)} شهر"),
                    new("hierarchy", "المشرف والمدير ودعم المنطقة", hire * hierarchy * months, $"{hire} مندوب × {N(hierarchy)} شهرياً (مشرف {N(p[CostKeys.SupervisionShare])} + مدير {N(p[CostKeys.ManagementShare])} + منطقة {N(p[CostKeys.RegionSupport])})"),
                    new("fleet", "الوقود وإهلاك المركبات", gross * Ratio(basisStatement.Fuel + basisStatement.Depreciation), $"{N1(Ratio(basisStatement.Fuel + basisStatement.Depreciation) * 100)}% من المبيعات بحسب الكيلومترات {where}"),
                    new("time", "وقت الزيارات", gross * Ratio(basisStatement.TimeCost + basisStatement.FieldEstimate), $"{N1(Ratio(basisStatement.TimeCost + basisStatement.FieldEstimate) * 100)}% من المبيعات {where}"),
                    new("credit", "تمويل الائتمان", gross * Ratio(basisStatement.CreditCost), $"{N1(Ratio(basisStatement.CreditCost) * 100)}% من المبيعات {where}"),
                    new("commission", "عمولة المناديب", gross * Ratio(basisStatement.Commission), $"{N1(Ratio(basisStatement.Commission) * 100)}% من المبيعات {where}"),
                    new("discounts", "الخصومات للعملاء", gross * Ratio(basisStatement.Discounts), $"{N1(Ratio(basisStatement.Discounts) * 100)}% من المبيعات {where}"),
                }.Where(l => l.Amount != 0).Select(l => l with { Amount = R(l.Amount) }).ToList();

                // صافي الربح في كل خيار: البضاعة ومرتجعاتها واحدة
                var directNet = gross + s.Returns + s.Cogs - directOption.Sum(l => l.Amount);
                var partnerCost = partnerOption.Sum(l => l.Amount);
                var directCost = directOption.Sum(l => l.Amount);
                var gap = repMonthly == 0 ? 0 : directNet - s.NetProfit;
                var material = Math.Abs(gap) >= Math.Max(1, gross) * 0.02m;
                var place = territory is { } tt ? names.GetValueOrDefault(tt) ?? "منطقته" : "منطقته";
                var (winner, decision) = repMonthly == 0
                    ? ("None", "لا مناديب في الفترة لقياس تكلفة التغطية المباشرة")
                    : !material
                        ? ("Even", $"الخياران متقاربان في {place} (فرق {N(Math.Abs(gap))}): يبقى الشريك ما لم تتغير شروطه")
                        : gap > 0
                            ? ("Direct", $"التغطية بمناديب الشركة في {place} أربح بـ {N(gap)} في الفترة ({hire} مندوب)")
                            : ("Partner", $"استمرار {(g.Key.Channel == Channels.Agent ? "الوكيل" : "الموزع")} في {place} أربح بـ {N(-gap)} من استبداله بمناديب");
                var verdict = winner switch
                {
                    "Direct" => "التغطية بالمناديب أربح",
                    "Partner" => "الشريك أربح",
                    "Even" => "متقاربان",
                    _ => "لا يمكن المقارنة",
                };
                return new ChannelCostRow(
                    g.Key.PartnerId!.Value, g.Key.PartnerName ?? "—", g.Key.Channel, territory, territory is { } t ? names.GetValueOrDefault(t) : null,
                    R(s.GrossSales), R(s.NetSales), R(s.NetProfit), R(partnerCost), P(gross == 0 ? 0 : partnerCost / gross), P(gross == 0 ? 0 : directCost / gross),
                    R(directCost), R(partnerCost - directCost), Math.Round(needed, 1),
                    useLocal ? "نسب تكلفة مناديب منطقة الشريك نفسها" : "متوسط تكلفة المناديب في الشركة (لا مناديب في منطقته)", verdict,
                    R(-s.Cogs), partnerOption, directOption, R(directNet), hire, R(gap), decision, winner);
            })
            .OrderByDescending(r => r.ProfitGap)
            .ToList();

        return new ChannelComparison(from, to, P(directPercent), R(repMonthly), result);
    }

    private static decimal R(decimal v) => Math.Round(v, 0);

    private static decimal P(decimal ratio) => Math.Round(ratio * 100, 1);

    private static string N(decimal v) => Math.Round(v).ToString("#,0", System.Globalization.CultureInfo.InvariantCulture);

    private static string N1(decimal v) => v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
}
