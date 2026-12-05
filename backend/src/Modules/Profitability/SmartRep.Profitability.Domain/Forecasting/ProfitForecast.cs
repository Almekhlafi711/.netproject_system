using SmartRep.Profitability.Domain.Analysis;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Profitability.Domain.Forecasting;

/// <summary>
/// نتيجة تنبؤ محفوظة لمركز ربحية (UC-34 الخطوة 6): حالته وتقديره ومؤشراته وأسباب تراجعه، والسلسلة الأسبوعية
/// التي بُني عليها. كل تشغيل يحفظ نسخة جديدة ويعلّم السابقة «غير الأخيرة»، فيبقى تاريخ التنبؤات للمقارنة.
/// </summary>
[NotAudited("توقع يحسبه النظام ويعيد حسابه")]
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
