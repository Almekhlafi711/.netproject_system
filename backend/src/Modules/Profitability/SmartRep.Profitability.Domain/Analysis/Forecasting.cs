using System.Globalization;

namespace SmartRep.Profitability.Domain.Analysis;

// ============================================================================
// التنبؤ والإنذار المبكر (FR-29 / UC-34): لكل مركز ربحية سلسلة أسبوعية لمؤشراته في فترة التحليل المضبوطة،
// يُحتسب اتجاه كل مؤشر بالانحدار الخطي، ويُقدَّر صافي ربحه في فترة التنبؤ المضبوطة، وتُحدَّد المؤشرات المتدهورة
// المسببة وأثر كل منها بالريال. دالة نقية بلا قاعدة بيانات فتُختبر بأرقام معروفة.
//
// التقدير = مستوى آخر أربعة أسابيع + الميل × المسافة حتى منتصف فترة التنبؤ، مضروباً في أسابيعها. المستوى من
// الأسابيع الأخيرة لا من متوسط الفترة كلها، فلا يغطي ماضٍ جيد على تراجع حديث.
// ============================================================================

/// <summary>أرقام مركز ربحية في أسبوع واحد (التكاليف موجبة). FieldCost: الوقود والإهلاك ووقت الطريق (جزء من تكلفة الخدمة).</summary>
public sealed record PeriodFigures(
    DateOnly Start, decimal GrossSales, decimal NetSales, decimal GrossProfit, decimal CostToServe, decimal CreditCost, decimal Returns, decimal NetProfit,
    decimal FieldCost = 0);

public enum ForecastStatus
{
    /// <summary>صافي الربح المتوقع في فترة التنبؤ سالب: يُنذَر به وتُقترح له توصية.</summary>
    AtRisk = 0,

    /// <summary>موجب لكنه يتراجع بوضوح.</summary>
    Declining = 1,

    Stable = 2,
    Improving = 3,

    /// <summary>لم تكتمل فترة التحليل للطرف: يؤجَّل تنبؤه.</summary>
    InsufficientData = 4,
}

/// <summary>السبب الرئيسي للتراجع (UC-35 الخطوة 1).</summary>
public enum DeclineCause
{
    None = 0,
    Volume = 1,

    /// <summary>مزيج المنتجات: هبوط الهامش المجمل.</summary>
    Mix = 2,

    /// <summary>تكلفة المسار والخدمة نسبةً من المبيعات.</summary>
    RouteCost = 3,

    /// <summary>الائتمان: بطء التحصيل وارتفاع تكلفة التمويل.</summary>
    Credit = 4,

    Returns = 5,
}

public sealed record IndicatorTrend(string Key, string Name, string Unit, decimal Average, decimal SlopePerWeek, bool Worsening, decimal ImpactOverHorizon);

/// <summary>
/// نتيجة تقييم مركز: الحالة والتقدير والمؤشرات والأسباب. DaysToLoss: بعد كم يوماً يتحول صافي الربح الأسبوعي إلى خسارة إن استمر
/// النمط (0 = خاسر الآن، null = لا يتحول ضمن الاتجاه). Pattern: النمط الخفي إن وُجد (مبيعات تتصاعد والربحية تتآكل).
/// </summary>
public sealed record ForecastOutcome(
    ForecastStatus Status, decimal PeriodNetProfit, decimal WeeklyAverage, decimal SlopePerWeek, decimal ForecastNetProfit,
    IReadOnlyList<IndicatorTrend> Indicators, DeclineCause PrimaryCause, IReadOnlyList<string> Causes, int? DaysToLoss = null, string? Pattern = null);

public static class Forecaster
{
    public const int MinWeeks = 4;

    // عتبات التدهور الأسبوعي — قرار تحليلي موثّق في مكان واحد
    private const decimal VolumeDropShare = 0.03m;  // هبوط المبيعات 3% من متوسطها أسبوعياً
    private const decimal MarginDrop = 0.15m;       // نقاط هامش أسبوعياً
    private const decimal CostRise = 0.15m;         // نقاط تكلفة خدمة أسبوعياً
    private const decimal CreditRise = 0.05m;       // نقاط تكلفة ائتمان أسبوعياً
    private const decimal ReturnsRise = 0.10m;      // نقاط مرتجعات أسبوعياً
    private const decimal FieldRise = 0.10m;        // نقاط وقود وإهلاك ووقت طريق أسبوعياً

    /// <summary>انحدار خطي بالمربعات الصغرى على x = 0..n-1: (الميل، التقاطع).</summary>
    public static (decimal Slope, decimal Intercept) Regress(IReadOnlyList<decimal> y)
    {
        var n = y.Count;
        if (n == 0)
        {
            return (0, 0);
        }

        if (n == 1)
        {
            return (0, y[0]);
        }

        decimal sx = 0, sy = 0, sxy = 0, sxx = 0;
        for (var i = 0; i < n; i++)
        {
            sx += i;
            sy += y[i];
            sxy += i * y[i];
            sxx += i * i;
        }

        var denominator = n * sxx - sx * sx;
        var slope = denominator == 0 ? 0 : (n * sxy - sx * sy) / denominator;
        return (slope, (sy - slope * sx) / n);
    }

    /// <param name="weeks">الأسابيع مرتبة من الأقدم.</param>
    /// <param name="horizonDays">فترة التنبؤ المضبوطة.</param>
    /// <param name="sufficient">هل اكتملت فترة التحليل للطرف (له تاريخ يسبق بدايتها)؟</param>
    public static ForecastOutcome Assess(IReadOnlyList<PeriodFigures> weeks, int horizonDays, bool sufficient)
    {
        var period = weeks.Sum(w => w.NetProfit);
        if (!sufficient || weeks.Count < MinWeeks)
        {
            return new ForecastOutcome(ForecastStatus.InsufficientData, R(period), 0, 0, 0, [], DeclineCause.None,
                [$"بيانات غير كافية: يلزم تاريخ يغطي فترة التحليل كاملة ({weeks.Count} أسبوع متاح) — يؤجَّل التنبؤ حتى تكتمل"]);
        }

        var n = weeks.Count;
        var h = Math.Max(1m, horizonDays / 7m);
        var profit = weeks.Select(w => w.NetProfit).ToList();
        var (slope, _) = Regress(profit);
        var recent = Math.Min(4, n);
        var level = profit.Skip(n - recent).Average();
        var levelAt = n - (recent + 1) / 2m;
        var middle = n - 1 + (h + 1) / 2;
        var forecast = (level + slope * (middle - levelAt)) * h;
        var weekly = period / n;

        var sales = weeks.Select(w => w.NetSales).ToList();
        var avgSales = sales.Average();
        var active = weeks.Where(w => w.NetSales > 0).ToList();
        decimal Ratio(Func<PeriodFigures, decimal> part, Func<PeriodFigures, decimal> whole) =>
            active.Sum(whole) == 0 ? 0 : active.Sum(part) / active.Sum(whole) * 100;
        decimal SlopeOf(Func<PeriodFigures, decimal> ratio) => active.Count < 3 ? 0 : Regress(active.Select(ratio).ToList()).Slope;

        // الأثر على الربح في فترة التنبؤ: الفرق عن متوسط الفترة (الذي مركزه منتصفها) لكل أسبوع قادم
        var distance = h * n / 2 + h * (h + 1) / 2;
        var contribution = Ratio(w => w.GrossProfit - w.CostToServe, w => w.NetSales) / 100;

        var volumeSlope = Regress(sales).Slope;
        var marginSlope = SlopeOf(w => w.NetSales == 0 ? 0 : w.GrossProfit / w.NetSales * 100);
        var costSlope = SlopeOf(w => w.NetSales == 0 ? 0 : w.CostToServe / w.NetSales * 100);
        var creditSlope = SlopeOf(w => w.NetSales == 0 ? 0 : w.CreditCost / w.NetSales * 100);
        var returnsSlope = SlopeOf(w => w.GrossSales == 0 ? 0 : w.Returns / w.GrossSales * 100);
        var fieldSlope = SlopeOf(w => w.NetSales == 0 ? 0 : w.FieldCost / w.NetSales * 100);

        var indicators = new List<IndicatorTrend>
        {
            new("volume", "صافي المبيعات الأسبوعي", "ر.ي", R(avgSales), R(volumeSlope),
                avgSales > 0 && volumeSlope < -VolumeDropShare * avgSales, R(Math.Max(0, -volumeSlope * distance * contribution))),
            new("margin", "الهامش المجمل (مزيج المنتجات)", "%", P(Ratio(w => w.GrossProfit, w => w.NetSales)), P(marginSlope),
                marginSlope < -MarginDrop, R(Math.Max(0, -marginSlope / 100 * avgSales * distance))),
            new("cost", "تكلفة الخدمة والمسار من المبيعات", "%", P(Ratio(w => w.CostToServe, w => w.NetSales)), P(costSlope),
                costSlope > CostRise, R(Math.Max(0, costSlope / 100 * avgSales * distance))),
            new("credit", "تكلفة الائتمان (سرعة التحصيل)", "%", P(Ratio(w => w.CreditCost, w => w.NetSales)), P(creditSlope),
                creditSlope > CreditRise, R(Math.Max(0, creditSlope / 100 * avgSales * distance))),
            new("returns", "المرتجعات من الإجمالي", "%", P(Ratio(w => w.Returns, w => w.GrossSales)), P(returnsSlope),
                returnsSlope > ReturnsRise, R(Math.Max(0, returnsSlope / 100 * avgSales * distance))),

            // جزء من تكلفة الخدمة يُعرض منفصلاً لأنه أوضح إشارات النمط الخفي (لا يدخل أسباب التراجع كي لا يُعدّ مرتين)
            new("field", "الوقود والإهلاك ووقت الطريق من المبيعات", "%", P(Ratio(w => w.FieldCost, w => w.NetSales)), P(fieldSlope),
                fieldSlope > FieldRise, R(Math.Max(0, fieldSlope / 100 * avgSales * distance))),
        };

        // نقطة التحول إلى الخسارة: خط الاتجاه الأسبوعي (المستوى الأخير + الميل) يعبر الصفر بعد كم يوماً من نهاية الفترة
        var nowAt = n - 0.5m;
        var weeklyNow = level + slope * (nowAt - levelAt);
        int? daysToLoss = weeklyNow <= 0 ? 0
            : slope < 0 ? (int)Math.Ceiling((levelAt - level / slope - nowAt) * 7)
            : null;
        var turnsWithinHorizon = daysToLoss is > 0 && daysToLoss <= horizonDays;

        var status = forecast < 0 || turnsWithinHorizon ? ForecastStatus.AtRisk
            : slope < 0 && forecast < weekly * h * 0.85m ? ForecastStatus.Declining
            : slope > 0 && forecast > weekly * h * 1.05m ? ForecastStatus.Improving
            : ForecastStatus.Stable;

        var worsening = indicators.Where(i => i.Worsening && i.Key != "field").OrderByDescending(i => i.ImpactOverHorizon).ToList();
        var primary = worsening.Count > 0 ? CauseOf(worsening[0].Key)
            : status == ForecastStatus.AtRisk
                // خسارة هيكلية بلا تدهور حديث: هامش مجمل سالب سببه السعر/الخصم (المزيج)، وإلا ما تجاوز فيه المركز مجمل ربحه
                ? Ratio(w => w.GrossProfit, w => w.NetSales) <= 0 || Ratio(w => w.CostToServe, w => w.NetSales) <= Ratio(w => w.GrossProfit, w => w.NetSales)
                    ? DeclineCause.Mix
                    : DeclineCause.RouteCost
                : DeclineCause.None;

        var causes = new List<string>();
        var analysisDays = n * 7;
        var endOfPeriod = weeks[^1].Start.AddDays(6);
        if (turnsWithinHorizon)
        {
            causes.Add($"بناءً على نمط الأداء لآخر {analysisDays} يوماً يتحول من الربح إلى خسارة تشغيلية صافية خلال {daysToLoss} يوماً (نحو {endOfPeriod.AddDays(daysToLoss!.Value):yyyy-MM-dd}) إذا استمر على النمط نفسه");
        }
        else if (daysToLoss == 0 && status == ForecastStatus.AtRisk)
        {
            causes.Add($"خاسر الآن: صافي ربحه الأسبوعي على اتجاه آخر {analysisDays} يوماً {N(weeklyNow)}");
        }

        // النمط الخفي: المبيعات لا تتراجع (بل تتصاعد) بينما الربحية تتآكل من تحتها
        var hidden = new List<string>();
        if (marginSlope < -MarginDrop)
        {
            hidden.Add($"الهامش المجمل يتراجع {N1(-marginSlope)} نقطة أسبوعياً");
        }

        if (fieldSlope > FieldRise)
        {
            hidden.Add($"الوقود والإهلاك ووقت الطريق ترتفع {N1(fieldSlope)} نقطة من المبيعات أسبوعياً");
        }
        else if (costSlope > CostRise)
        {
            hidden.Add($"تكلفة الخدمة ترتفع {N1(costSlope)} نقطة من المبيعات أسبوعياً");
        }

        if (creditSlope > CreditRise)
        {
            hidden.Add($"التحصيل يتباطأ (تكلفة الائتمان +{N1(creditSlope)} نقطة أسبوعياً)");
        }

        var pattern = volumeSlope >= 0 && hidden.Count > 0
            ? $"نمط خفي: المبيعات {(volumeSlope > 0 ? $"تتصاعد ظاهرياً (+{N(volumeSlope)} أسبوعياً)" : "ثابتة")} بينما {string.Join("، و", hidden)}"
            : null;

        if (status is ForecastStatus.AtRisk or ForecastStatus.Declining)
        {
            causes.Add($"صافي الربح المتوقع خلال {horizonDays} يوماً {N(forecast)} مقابل {N(weekly * h)} لو بقي على متوسط الفترة (الميل {N(slope)} أسبوعياً)");
            causes.AddRange(worsening.Select(i => i.Unit == "%"
                ? $"{i.Name}: {N1(i.Average)}% ويتغير {Signed(i.SlopePerWeek)} نقطة أسبوعياً — أثره {N(i.ImpactOverHorizon)}"
                : $"{i.Name}: متوسط {N(i.Average)} ويتغير {Signed(i.SlopePerWeek)} أسبوعياً — أثره {N(i.ImpactOverHorizon)}"));
            if (worsening.Count == 0 && status == ForecastStatus.AtRisk)
            {
                var margin = Ratio(w => w.GrossProfit, w => w.NetSales);
                causes.Add(margin <= 0
                    ? $"خسارة هيكلية: الهامش المجمل سالب ({N1(margin)}%) — الخصومات تتجاوز هامش الأصناف قبل أي تكلفة"
                    : primary == DeclineCause.RouteCost
                        ? $"خسارة هيكلية: تكلفة الخدمة {N1(Ratio(w => w.CostToServe, w => w.NetSales))}% من المبيعات تتجاوز الهامش المجمل {N1(margin)}%"
                        : $"خسارة هيكلية: الهامش المجمل {N1(margin)}% لا يغطي تكلفة الخدمة");
            }
        }

        return new ForecastOutcome(status, R(period), R(weekly), R(slope), R(forecast), indicators, primary, causes, daysToLoss, pattern);
    }

    public static DeclineCause CauseOf(string indicator) => indicator switch
    {
        "volume" => DeclineCause.Volume,
        "margin" => DeclineCause.Mix,
        "cost" => DeclineCause.RouteCost,
        "credit" => DeclineCause.Credit,
        "returns" => DeclineCause.Returns,
        _ => DeclineCause.None,
    };

    private static decimal R(decimal v) => Math.Round(v, 0);

    private static decimal P(decimal v) => Math.Round(v, 2);

    private static string N(decimal v) => Math.Round(v).ToString("#,0", CultureInfo.InvariantCulture);

    private static string N1(decimal v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    private static string Signed(decimal v) => (v > 0 ? "+" : string.Empty) + v.ToString("#,0.##", CultureInfo.InvariantCulture);
}

/// <summary>الإجراءات الوقائية المسموح باقتراحها (UC-35: «تعريف أنواع الإجراءات المسموح باقتراحها»).</summary>
public enum RecommendationAction
{
    /// <summary>تعديل المسار: تخفيف زيارة العملاء الخاسرين (خطة الأسبوع القادم بدونهم).</summary>
    RouteAdjustment = 0,

    /// <summary>حصص الأصناف الاستراتيجية: هدف الشهر القادم بمزيج أعلى هامشاً.</summary>
    StrategicQuota = 1,

    /// <summary>تجميد البيع الآجل للعملاء المتأخرين (أو للشريك).</summary>
    CreditFreeze = 2,

    /// <summary>مراجعة الخصم التجاري للشريك إلى حد يُبقي هامشاً صافياً بعد تكاليف القناة الفعلية.</summary>
    TermsReview = 3,
}

public static class RecommendationRules
{
    /// <summary>الإجراء المناسب لسبب التراجع؛ لا إجراء لما لا تملك المنصة رافعته (حجم المبيعات، المرتجعات).</summary>
    public static RecommendationAction? ActionFor(DeclineCause cause, bool partner) => (cause, partner) switch
    {
        (DeclineCause.Credit, _) => RecommendationAction.CreditFreeze,
        (DeclineCause.Mix, false) => RecommendationAction.StrategicQuota,
        (DeclineCause.RouteCost, false) => RecommendationAction.RouteAdjustment,

        // للشريك: الهامش يأكله الخصم التجاري وتكاليف القناة (حوافز ونقل وترويج) — رافعتها شروط العقد
        (DeclineCause.Mix or DeclineCause.RouteCost, true) => RecommendationAction.TermsReview,
        _ => null,
    };
}
