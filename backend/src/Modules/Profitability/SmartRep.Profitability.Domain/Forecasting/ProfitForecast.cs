using SmartRep.Profitability.Domain.Analysis;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Profitability.Domain.Forecasting;

/// <summary>
/// نتيجة تنبؤ محفوظة لمركز ربحية (UC-34 الخطوة 6): حالته وتقديره ومؤشراته وأسباب تراجعه، والسلسلة الأسبوعية
/// التي بُني عليها. كل تشغيل يحفظ نسخة جديدة ويعلّم السابقة «غير الأخيرة»، فيبقى تاريخ التنبؤات للمقارنة.
/// </summary>
public sealed class ProfitForecast : Entity
{
    private ProfitForecast(Guid id)
        : base(id)
    {
    }

    private ProfitForecast()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TeamId { get; private set; }

    /// <summary>Direct (مندوب) أو Distributor أو Agent.</summary>
    public string CenterKind { get; private set; } = null!;

    /// <summary>مركز الربحية المتنبأ له (مندوب، عميل، شريك...).</summary>
    public Guid CenterId { get; private set; }

    /// <summary>اسم المركز (نسخة للعرض).</summary>
    public string CenterName { get; private set; } = null!;

    /// <summary>بداية فترة التحليل.</summary>
    public DateOnly AnalysisFrom { get; private set; }

    /// <summary>نهاية فترة التحليل.</summary>
    public DateOnly AnalysisTo { get; private set; }

    /// <summary>أفق التنبؤ بالأيام.</summary>
    public int HorizonDays { get; private set; }

    public ForecastStatus Status { get; private set; }

    /// <summary>صافي الربح الفعلي في فترة التحليل.</summary>
    public decimal PeriodNetProfit { get; private set; }

    /// <summary>متوسط صافي الربح الأسبوعي.</summary>
    public decimal WeeklyAverage { get; private set; }

    /// <summary>ميل الاتجاه: تغيّر صافي الربح أسبوعياً (انحدار خطي)؛ السالب تراجع.</summary>
    public decimal SlopePerWeek { get; private set; }

    /// <summary>صافي الربح المتوقع في نهاية الأفق.</summary>
    public decimal ForecastNetProfit { get; private set; }

    /// <summary>السبب الرئيسي للتراجع.</summary>
    public DeclineCause PrimaryCause { get; private set; }

    /// <summary>الأسباب بلغة المدير، سطراً سطراً.</summary>
    public string Causes { get; private set; } = string.Empty;

    /// <summary>السلسلة الأسبوعية (JSON) للرسم.</summary>
    public string SeriesJson { get; private set; } = "[]";

    /// <summary>مؤشرات التحليل التفصيلية بصيغة JSON (الهامش والتكاليف والائتمان أسبوعاً بأسبوع).</summary>
    public string IndicatorsJson { get; private set; } = "[]";

    /// <summary>بعد كم يوماً يتحول إلى خسارة صافية إن استمر النمط (0 = خاسر الآن).</summary>
    public int? DaysToLoss { get; private set; }

    /// <summary>النمط الخفي: مبيعات تتصاعد ظاهرياً والربحية تتآكل من تحتها.</summary>
    public string? Pattern { get; private set; }

    /// <summary>آخر تنبؤ لهذا المركز؛ الأقدم يبقى للتاريخ.</summary>
    public bool IsLatest { get; private set; }

    /// <summary>هل أُرسل إنذار بهذا التنبؤ (لمنع تكراره)؟</summary>
    public bool Alerted { get; private set; }

    /// <summary>وقت تشغيل التنبؤ (UTC).</summary>
    public DateTime RunAtUtc { get; private set; }

    public static ProfitForecast Create(
        Guid companyId, Guid branchId, Guid? teamId, string centerKind, Guid centerId, string centerName, DateOnly from, DateOnly to, int horizonDays,
        ForecastOutcome outcome, string seriesJson, string indicatorsJson, DateTime nowUtc) => new(SequentialGuid.New())
        {
            CompanyId = companyId,
            BranchId = branchId,
            TeamId = teamId,
            CenterKind = centerKind,
            CenterId = centerId,
            CenterName = centerName,
            AnalysisFrom = from,
            AnalysisTo = to,
            HorizonDays = horizonDays,
            Status = outcome.Status,
            PeriodNetProfit = outcome.PeriodNetProfit,
            WeeklyAverage = outcome.WeeklyAverage,
            SlopePerWeek = outcome.SlopePerWeek,
            ForecastNetProfit = outcome.ForecastNetProfit,
            PrimaryCause = outcome.PrimaryCause,
            Causes = string.Join('\n', outcome.Causes) is { Length: > 2000 } c ? c[..2000] : string.Join('\n', outcome.Causes),
            SeriesJson = seriesJson,
            IndicatorsJson = indicatorsJson,
            DaysToLoss = outcome.DaysToLoss,
            Pattern = outcome.Pattern is { Length: > 500 } pt ? pt[..500] : outcome.Pattern,
            IsLatest = true,
            RunAtUtc = nowUtc,
        };

    public void Supersede() => IsLatest = false;

    public void MarkAlerted() => Alerted = true;
}

public enum RecommendationStatus
{
    /// <summary>اقترحها المحرك وتنتظر مراجعة مدير المبيعات.</summary>
    Proposed = 0,

    /// <summary>قبلها مدير المبيعات ورُفعت لدورة الاعتماد.</summary>
    Submitted = 1,

    /// <summary>اعتُمدت وطُبّقت في الوحدة المعنية.</summary>
    Applied = 2,

    /// <summary>رفضها مدير المبيعات بسبب.</summary>
    Dismissed = 3,

    /// <summary>رفضها المعتمِد فعادت بلا تطبيق.</summary>
    Rejected = 4,
}

/// <summary>
/// توصية وقائية لطرف متراجع (FR-31 / UC-35): الإجراء ومعطياته وأثره المتوقع وسببه. لا تُطبَّق إلا بعد اعتمادها:
/// يقبلها مدير المبيعات فتُرفع للاعتماد، وعند الاعتماد النهائي تُطبَّق في الوحدة المعنية ويُسجَّل أثرها.
/// </summary>
public sealed class Recommendation : AggregateRoot
{
    private Recommendation(Guid id)
        : base(id)
    {
    }

    private Recommendation()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TeamId { get; private set; }

    /// <summary>التنبؤ الذي نشأت عنه التوصية.</summary>
    public Guid ForecastId { get; private set; }

    /// <summary>نوع مركز الربحية (مندوب، عميل، شريك...).</summary>
    public string CenterKind { get; private set; } = null!;

    /// <summary>المركز المعني.</summary>
    public Guid CenterId { get; private set; }

    /// <summary>اسم المركز (نسخة للعرض).</summary>
    public string CenterName { get; private set; } = null!;

    public RecommendationAction Action { get; private set; }

    /// <summary>سبب التراجع الذي تعالجه التوصية.</summary>
    public DeclineCause Cause { get; private set; }

    public string Title { get; private set; } = null!;

    /// <summary>المبرر بالأرقام.</summary>
    public string Rationale { get; private set; } = null!;

    /// <summary>الأثر الشهري المتوقع على صافي الربح (ريال).</summary>
    public decimal ExpectedMonthlyImpact { get; private set; }

    /// <summary>معطيات الإجراء (JSON): العملاء المستبعدون أو المجمَّدون، أو مزيج الهدف المقترح.</summary>
    public string ParametersJson { get; private set; } = "{}";

    public RecommendationStatus Status { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public string? ReviewedByName { get; private set; }

    public DateTime? ReviewedAtUtc { get; private set; }

    /// <summary>سبب الاستبعاد إن رُفضت.</summary>
    public string? DismissReason { get; private set; }

    public string? DecidedByName { get; private set; }

    public DateTime? DecidedAtUtc { get; private set; }

    public string? DecisionNote { get; private set; }

    /// <summary>ما نُفّذ فعلاً عند التطبيق.</summary>
    public string? AppliedResult { get; private set; }

    public static Recommendation Create(
        ProfitForecast forecast, RecommendationAction action, string title, string rationale, decimal impact, string parametersJson, DateTime nowUtc) =>
        new(SequentialGuid.New())
        {
            CompanyId = forecast.CompanyId,
            BranchId = forecast.BranchId,
            TeamId = forecast.TeamId,
            ForecastId = forecast.Id,
            CenterKind = forecast.CenterKind,
            CenterId = forecast.CenterId,
            CenterName = forecast.CenterName,
            Action = action,
            Cause = forecast.PrimaryCause,
            Title = title.Length > 200 ? title[..200] : title,
            Rationale = rationale.Length > 2000 ? rationale[..2000] : rationale,
            ExpectedMonthlyImpact = Math.Round(impact, 0),
            ParametersJson = parametersJson,
            Status = RecommendationStatus.Proposed,
            CreatedAtUtc = nowUtc,
        };

    public bool IsOpen => Status is RecommendationStatus.Proposed or RecommendationStatus.Submitted;

    /// <summary>قبول مدير المبيعات: تُرفع لدورة الاعتماد (UC-35 الخطوة 5).</summary>
    public Result Submit(string byName, DateTime nowUtc)
    {
        if (Status != RecommendationStatus.Proposed)
        {
            return Result.Failure(ProfitabilityErrors.RecommendationNotProposed);
        }

        Status = RecommendationStatus.Submitted;
        ReviewedByName = byName;
        ReviewedAtUtc = nowUtc;
        return Result.Success();
    }

    /// <summary>رفض مدير المبيعات: تُغلق مع تسجيل السبب.</summary>
    public Result Dismiss(string byName, string reason, DateTime nowUtc)
    {
        if (Status != RecommendationStatus.Proposed)
        {
            return Result.Failure(ProfitabilityErrors.RecommendationNotProposed);
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(ProfitabilityErrors.DismissReasonRequired);
        }

        Status = RecommendationStatus.Dismissed;
        ReviewedByName = byName;
        ReviewedAtUtc = nowUtc;
        DismissReason = reason.Trim();
        return Result.Success();
    }

    public void MarkApplied(string decidedBy, string? note, string result, DateTime nowUtc)
    {
        Status = RecommendationStatus.Applied;
        DecidedByName = decidedBy;
        DecisionNote = note;
        DecidedAtUtc = nowUtc;
        AppliedResult = result.Length > 500 ? result[..500] : result;
    }

    public void MarkRejected(string decidedBy, string? note, DateTime nowUtc)
    {
        Status = RecommendationStatus.Rejected;
        DecidedByName = decidedBy;
        DecisionNote = note;
        DecidedAtUtc = nowUtc;
    }

    /// <summary>أعادها المعتمِد للتعديل: ترجع لمراجعة مدير المبيعات.</summary>
    public void ReturnForReview(string decidedBy, string? note, DateTime nowUtc)
    {
        Status = RecommendationStatus.Proposed;
        DecidedByName = decidedBy;
        DecisionNote = note;
        DecidedAtUtc = nowUtc;
    }
}
