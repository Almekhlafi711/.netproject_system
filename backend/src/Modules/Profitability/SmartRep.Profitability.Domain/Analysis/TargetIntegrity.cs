using System.Globalization;
using SmartRep.Profitability.Domain.Ledger;

namespace SmartRep.Profitability.Domain.Analysis;

// ============================================================================
// كشف تحايل الأهداف (FR-28): مقارنة إنجاز الهدف النقدي بإنجاز مزيج المنتجات، وتمييز من بلغ هدفه عبر
// أصناف منخفضة الهامش أو بخصومات أعلى من المعتاد. دالة نقية بلا قاعدة بيانات: تأخذ هدف المندوب ومبيعاته
// مصنفة بالفئة والصنف، وهوامش الشركة المرجعية، وتُخرج الحكم وأسبابه بلغة المدير.
//
// إنجاز المزيج = Σ min(الفعلي للفئة، هدفها) ÷ إجمالي الهدف: البيع الزائد في فئة لا يعوّض نقص أخرى.
// الفجوة = min(الإنجاز النقدي، 100) − إنجاز المزيج (من تجاوز هدف كل فئة لا فجوة له مهما زاد).
//
// تفكيك الهامش بهوامش الشركة المرجعية للفترة نفسها (فلا يتغير الحكم بتغير من ينظر):
//   هامش مزيج الهدف  → هامش مزيج الفئات الفعلي : أثر مزيج الفئات (فئات أرخص هامشاً من المستهدف)
//   هامش مزيج الفئات → هامش مزيج الأصناف       : أثر الأصناف داخل الفئة (الأصناف السهلة منخفضة الهامش)
//   هامش مزيج الأصناف → الهامش المحقق           : أثر السعر (خصومات المندوب وقوائم أسعار عملائه)
// مجموع الأثرين الأولين هو «البلوغ عبر أصناف منخفضة الهامش».
// ============================================================================

/// <summary>حكم الكشف على مندوب.</summary>
public static class TargetVerdicts
{
    /// <summary>بلغ الهدف النقدي عبر أصناف منخفضة الهامش (جوهر FR-28).</summary>
    public const string Gaming = "Gaming";

    /// <summary>بلغ الهدف بخصومات أعلى من متوسط الشركة أثّرت في هامشه.</summary>
    public const string Discounting = "Discounting";

    /// <summary>إشارة تستحق المتابعة دون أن تبلغ حد الحكم.</summary>
    public const string Watch = "Watch";

    public const string Balanced = "Balanced";

    /// <summary>لم يبلغ هدفه (أو وتيرته في الشهر الجاري).</summary>
    public const string Behind = "Behind";

    /// <summary>شهر لم يبدأ بعد.</summary>
    public const string NotStarted = "NotStarted";
}

/// <summary>أرقام مبيعات مجمعة من مكونات الدفتر: الإجمالي والخصم والصافي ومجمل الربح.</summary>
public sealed record SalesFigures(decimal Gross, decimal Discount, decimal Net, decimal GrossProfit)
{
    public static readonly SalesFigures Zero = new(0, 0, 0, 0);

    public decimal Margin => Net == 0 ? 0 : GrossProfit / Net;

    public decimal DiscountRate => Gross == 0 ? 0 : -Discount / Gross;

    public static SalesFigures Of(IEnumerable<(ProfitComponent Component, decimal Amount)> amounts)
    {
        decimal gross = 0, discount = 0, net = 0, cogs = 0;
        foreach (var (component, amount) in amounts)
        {
            switch (component)
            {
                case ProfitComponent.GrossSales:
                    gross += amount;
                    net += amount;
                    break;
                case ProfitComponent.Discount:
                    discount += amount;
                    net += amount;
                    break;
                case ProfitComponent.ReturnedSales:
                    net += amount;
                    break;
                case ProfitComponent.Cogs:
                case ProfitComponent.ReturnedCogs:
                    cogs += amount;
                    break;
            }
        }

        return new SalesFigures(gross, discount, net, net + cogs);
    }

    public static SalesFigures Sum(IEnumerable<SalesFigures> parts)
    {
        decimal gross = 0, discount = 0, net = 0, profit = 0;
        foreach (var p in parts)
        {
            gross += p.Gross;
            discount += p.Discount;
            net += p.Net;
            profit += p.GrossProfit;
        }

        return new SalesFigures(gross, discount, net, profit);
    }
}

/// <summary>مبيعات صنف (أو فئة بلا صنف) في الفترة.</summary>
public sealed record ProductSales(string Category, Guid? ProductId, SalesFigures Figures);

/// <summary>الهوامش المرجعية للشركة في الفترة: إجمالاً ولكل فئة ولكل صنف.</summary>
public sealed record MarginBenchmark(SalesFigures Company, IReadOnlyDictionary<string, SalesFigures> Categories, IReadOnlyDictionary<Guid, SalesFigures> Products)
{
    public static MarginBenchmark From(IReadOnlyCollection<ProductSales> sales) => new(
        SalesFigures.Sum(sales.Select(s => s.Figures)),
        sales.GroupBy(s => s.Category).ToDictionary(g => g.Key, g => SalesFigures.Sum(g.Select(x => x.Figures))),
        sales.Where(s => s.ProductId != null).GroupBy(s => s.ProductId!.Value).ToDictionary(g => g.Key, g => SalesFigures.Sum(g.Select(x => x.Figures))));

    public decimal MarginOf(string category) =>
        Categories.TryGetValue(category, out var c) && c.Net > 0 ? c.Margin : Company.Margin;

    public decimal MarginOf(string category, Guid? productId) =>
        productId is { } id && Products.TryGetValue(id, out var p) && p.Net > 0 ? p.Margin : MarginOf(category);
}

/// <summary>سطر مزيج الهدف: قيمة الفئة.</summary>
public sealed record TargetMixLine(string Category, decimal Amount);

public sealed record TargetCategoryRow(
    string Category, decimal Target, decimal Actual, decimal Achievement, decimal TargetShare, decimal ActualShare,
    decimal Margin, decimal RepMargin, bool InTarget);

/// <summary>نتيجة الكشف لمندوب: الإنجازان والفجوة، والهوامش الأربعة، وتفكيك الأثر بالريال، والحكم وأسبابه.</summary>
public sealed record TargetAssessment(
    decimal Target, decimal Actual, decimal CashAchievement, decimal MixAchievement, decimal Gap,
    decimal ExpectedMargin, decimal MixMargin, decimal ItemMargin, decimal RealizedMargin,
    decimal MixLoss, decimal ItemLoss, decimal PriceLoss, decimal DiscountRate, decimal OffTargetShare,
    string Verdict, IReadOnlyList<string> Reasons, IReadOnlyList<TargetCategoryRow> Categories)
{
    public bool Flagged => Verdict is TargetVerdicts.Gaming or TargetVerdicts.Discounting;
}

public static class TargetIntegrity
{
    // عتبات الحكم بالنقاط المئوية — قرار تحليلي موثّق هنا في مكان واحد.
    // تذبذب الفئات الطبيعي من شهر لآخر يصنع فجوة 5–10 نقاط عند الجميع، فالفجوة وحدها لا تكفي. وأثر مزيج الفئات
    // لا يُعد تحايلاً إلا مع تقصير فعلي في فئات الهدف، فمن بلغ هدف كل فئة ثم زاد بفئات أرخص لم يتحايل؛ أما
    // الأصناف الرخيصة داخل الفئة فلا تظهر في إنجاز الفئات، فتكفي وحدها.
    public const decimal AchievedAt = 95m;         // بلغ الهدف (أو وتيرته حتى اليوم)
    public const decimal GapAlert = 10m;           // فجوة الإنجاز النقدي عن إنجاز المزيج
    public const decimal GapWatch = 5m;
    public const decimal LowMarginAlert = 1m;      // انخفاض الهامش بسبب الأصناف (فئات + أصناف)
    public const decimal LowMarginWithGap = 0.3m;  // يكفي مع فجوة مزيج كبيرة
    public const decimal ItemAlert = 1m;           // أصناف رخيصة داخل الفئات تكفي وحدها
    public const decimal ItemWatch = 0.5m;
    public const decimal PriceWatch = 1m;          // أسعار أدنى من الشركة للأصناف نفسها
    public const decimal DiscountExcess = 1m;      // خصم أعلى من متوسط الشركة
    public const decimal Understated = 150m;       // إنجاز يدل على هدف موضوع دون المستوى الفعلي

    /// <param name="target">مزيج الهدف الشهري بالقيمة.</param>
    /// <param name="approved">هل الهدف معتمد؟ لا يُحكم بالتحايل على هدف غير معتمد.</param>
    /// <param name="sales">مبيعات المندوب في الفترة بالفئة والصنف.</param>
    /// <param name="benchmark">هوامش الشركة المرجعية للفترة نفسها.</param>
    /// <param name="elapsed">نسبة ما مضى من الشهر (1 لشهر مكتمل)؛ الهدف يُقاس بوتيرته.</param>
    /// <param name="isCurrent">الشهر الجاري (للصياغة).</param>
    public static TargetAssessment Assess(
        IReadOnlyList<TargetMixLine> target, bool approved, IReadOnlyList<ProductSales> sales, MarginBenchmark benchmark, decimal elapsed, bool isCurrent)
    {
        var lines = target.Select(l => (l.Category, Target: l.Amount * elapsed)).ToList();
        var targetTotal = lines.Sum(l => l.Target);
        var rep = SalesFigures.Sum(sales.Select(s => s.Figures));
        var actual = rep.Net;
        if (elapsed <= 0 || targetTotal <= 0)
        {
            return new TargetAssessment(
                R(target.Sum(t => t.Amount)), R(actual), 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, TargetVerdicts.NotStarted, ["الشهر لم يبدأ بعد"], []);
        }

        var byCategory = sales.GroupBy(s => s.Category).ToDictionary(g => g.Key, g => SalesFigures.Sum(g.Select(x => x.Figures)));
        var covered = lines.Sum(l => Math.Min(Math.Max(0, byCategory.GetValueOrDefault(l.Category)?.Net ?? 0), l.Target));
        var cash = Pct(actual / targetTotal);
        var mix = Pct(covered / targetTotal);
        var expectedMargin = lines.Sum(l => l.Target * benchmark.MarginOf(l.Category)) / targetTotal;
        var mixMargin = actual > 0 ? byCategory.Sum(kv => kv.Value.Net * benchmark.MarginOf(kv.Key)) / actual : expectedMargin;
        var itemMargin = actual > 0 ? sales.Sum(s => s.Figures.Net * benchmark.MarginOf(s.Category, s.ProductId)) / actual : mixMargin;
        var realized = actual > 0 ? rep.Margin : itemMargin;
        var mixLoss = (expectedMargin - mixMargin) * actual;
        var itemLoss = (mixMargin - itemMargin) * actual;
        var priceLoss = (itemMargin - realized) * actual;
        var inTarget = lines.Select(l => l.Category).ToHashSet();
        var offTarget = actual > 0 ? byCategory.Where(kv => !inTarget.Contains(kv.Key)).Sum(kv => kv.Value.Net) / actual : 0;

        var categories = lines
            .Select(l =>
            {
                var a = byCategory.GetValueOrDefault(l.Category);
                var net = a?.Net ?? 0;
                return new TargetCategoryRow(
                    l.Category, R(l.Target), R(net), l.Target > 0 ? Pct(net / l.Target) : 0, Pct(l.Target / targetTotal), actual > 0 ? Pct(net / actual) : 0,
                    Pct(benchmark.MarginOf(l.Category)), a is { Net: > 0 } ? Pct(a.Margin) : 0, true);
            })
            .Concat(byCategory.Where(kv => !inTarget.Contains(kv.Key)).Select(kv => new TargetCategoryRow(
                kv.Key, 0, R(kv.Value.Net), 0, 0, actual > 0 ? Pct(kv.Value.Net / actual) : 0, Pct(benchmark.MarginOf(kv.Key)), Pct(kv.Value.Margin), false)))
            .OrderByDescending(c => c.Margin)
            .ToList();

        var gap = Math.Min(cash, 100) - mix;
        var lowMarginDrop = Pct(expectedMargin - itemMargin);
        var itemDrop = Pct(mixMargin - itemMargin);
        var priceDrop = Pct(itemMargin - realized);
        var discountExcess = Pct(rep.DiscountRate - benchmark.Company.DiscountRate);
        var verdict = cash < AchievedAt ? TargetVerdicts.Behind
            : (gap >= GapAlert && lowMarginDrop >= LowMarginWithGap) || (gap >= GapWatch && lowMarginDrop >= LowMarginAlert) || itemDrop >= ItemAlert
                ? TargetVerdicts.Gaming
            : discountExcess >= DiscountExcess && priceLoss > 0 ? TargetVerdicts.Discounting
            : gap >= GapAlert || (gap >= GapWatch && lowMarginDrop >= LowMarginWithGap) || itemDrop >= ItemWatch || priceDrop >= PriceWatch
                ? TargetVerdicts.Watch
            : TargetVerdicts.Balanced;

        // لا يُحكم على مندوب بالتحايل على هدف لم يُعتمد: أقصى الحكم «للمتابعة»
        if (!approved && verdict is TargetVerdicts.Gaming or TargetVerdicts.Discounting)
        {
            verdict = TargetVerdicts.Watch;
        }

        var reasons = new List<string>();
        var pace = isCurrent ? " (بوتيرة اليوم)" : string.Empty;
        reasons.Add(verdict is TargetVerdicts.Behind or TargetVerdicts.Balanced || gap < GapWatch
            ? $"أنجز {N0(cash)}% من الهدف النقدي{pace} و{N0(mix)}% من مزيج المنتجات"
            : $"بلغ {N0(cash)}% من الهدف النقدي{pace} لكن {N0(mix)}% فقط من مزيج المنتجات");

        // أوضح فئة تجاوزها بهامش منخفض، وأوضح فئة قصّر فيها بهامش مرتفع
        var companyMargin = Pct(benchmark.Company.Margin);
        var over = categories.Where(c => c.InTarget && c.Achievement > 105 && c.Margin < companyMargin).OrderByDescending(c => c.Actual - c.Target).FirstOrDefault();
        if (over is not null)
        {
            reasons.Add($"تجاوز «{over.Category}» (هامش {N1(over.Margin)}%) إلى {N0(over.Achievement)}% من هدفها");
        }

        var under = categories.Where(c => c.InTarget && c.Achievement < 90 && c.Margin >= companyMargin).OrderBy(c => c.Achievement).FirstOrDefault();
        if (under is not null)
        {
            reasons.Add($"«{under.Category}» (هامش {N1(under.Margin)}%) عند {N0(under.Achievement)}% فقط");
        }

        if (lowMarginDrop >= LowMarginWithGap && mixLoss + itemLoss > 0)
        {
            reasons.Add($"الأصناف منخفضة الهامش كلّفت {N0(mixLoss + itemLoss)} من مجمل الربح: هامش مزيجه {N1(Pct(itemMargin))}% بدل {N1(Pct(expectedMargin))}% لمزيج الهدف"
                        + (itemLoss > 0 && mixLoss > 0 ? $" (الفئات {N0(mixLoss)}، والأصناف داخل الفئات {N0(itemLoss)})" : string.Empty));
        }

        if (discountExcess >= DiscountExcess)
        {
            reasons.Add(priceLoss > 0
                ? $"متوسط خصمه {N1(Pct(rep.DiscountRate))}% مقابل {N1(Pct(benchmark.Company.DiscountRate))}% للشركة، وكلّف السعر {N0(priceLoss)} من مجمل الربح"
                : $"متوسط خصمه {N1(Pct(rep.DiscountRate))}% مقابل {N1(Pct(benchmark.Company.DiscountRate))}% للشركة، دون أثر صافٍ على هامشه");
        }
        else if (priceDrop >= PriceWatch)
        {
            // الخصم ليس السبب: أسعار عملائه (قوائم الأسعار) للأصناف نفسها أدنى من متوسط الشركة
            var lowDiscount = rep.DiscountRate <= benchmark.Company.DiscountRate ? " مع خصم لا يتجاوز المتوسط" : string.Empty;
            reasons.Add($"يبيع الأصناف نفسها بهامش {N1(Pct(realized))}% مقابل {N1(Pct(itemMargin))}% بأسعار الشركة المعتادة{lowDiscount} — فرق أسعار عملائه كلّف {N0(priceLoss)}");
        }

        if (offTarget >= 0.05m)
        {
            reasons.Add($"{N0(Pct(offTarget))}% من مبيعاته في فئات خارج مزيج الهدف");
        }

        if (cash >= Understated)
        {
            reasons.Add("الهدف أقل كثيراً من مستوى مبيعاته الفعلي — يستحق مراجعة طريقة وضعه");
        }

        if (!approved)
        {
            reasons.Add("الهدف غير معتمد بعد");
        }

        return new TargetAssessment(
            R(target.Sum(t => t.Amount)), R(actual), cash, mix, Math.Round(gap, 1), Pct(expectedMargin), Pct(mixMargin), Pct(itemMargin), Pct(realized),
            R(mixLoss), R(itemLoss), R(priceLoss), Pct(rep.DiscountRate), Pct(offTarget), verdict, reasons, categories);
    }

    private static decimal Pct(decimal ratio) => Math.Round(ratio * 100, 1);

    private static decimal R(decimal v) => Math.Round(v, 0);

    private static string N0(decimal v) => Math.Round(v).ToString("#,0", CultureInfo.InvariantCulture);

    private static string N1(decimal v) => v.ToString("0.#", CultureInfo.InvariantCulture);
}
