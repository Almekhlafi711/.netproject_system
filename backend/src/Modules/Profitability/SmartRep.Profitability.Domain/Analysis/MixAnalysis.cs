using System.Globalization;

namespace SmartRep.Profitability.Domain.Analysis;

// ============================================================================
// كشف حقيقة الهوامش لدى الموزعين والوكلاء: هل يسحب الشريك كميات كبيرة من الأصناف ضعيفة الهامش ويهمل الأصناف
// الاستراتيجية؟ المقارنة بسعر القائمة (قبل الخصم التجاري) كي يُعزل أثر المزيج وحده عن أثر شروط العقد:
//   هامش مزيج الشريك = Σ حصة كل فئة من مسحوباته × هامش الفئة في الشركة
//   المرجع          = Σ حصة الفئة من مبيعات الشركة كلها × هامشها (= متوسط هامش الشركة)
// الفرق × مسحوباته = مجمل الربح الذي يضيع بسبب مزيجه وحده. دالة نقية فتُختبر بأرقام معروفة.
// ============================================================================

/// <summary>أرقام فئة أصناف: الإجمالي بسعر القائمة، وتكلفة البضاعة (موجبة)، والصافي بعد الخصومات.</summary>
public sealed record CategoryFigures(string Category, decimal GrossSales, decimal Cogs, decimal NetSales);

public sealed record CategoryMixShare(string Category, decimal Share, decimal CompanyShare, decimal Margin, bool Strategic, decimal GrossSales);

public enum MixVerdict
{
    /// <summary>يسحب الأصناف ضعيفة الهامش ويهمل الاستراتيجية بفارق واضح.</summary>
    LowMarginPull = 0,

    /// <summary>إشارة تستحق المتابعة دون أن تبلغ حد الحكم.</summary>
    Watch = 1,

    Balanced = 2,
}

public sealed record MixAssessment(
    decimal GrossSales, decimal NetSales, decimal ActualMargin, decimal MixMargin, decimal BenchmarkMargin, decimal MixLoss,
    decimal StrategicShare, decimal CompanyStrategicShare, MixVerdict Verdict, IReadOnlyList<string> Reasons, IReadOnlyList<CategoryMixShare> Categories);

public static class MixAnalysis
{
    // عتبات الحكم — قرار تحليلي موثّق في مكان واحد
    private const decimal PullGap = 2m;          // نقاط هامش دون المرجع
    private const decimal WatchGap = 1m;
    private const decimal StrategicRatio = 0.75m; // حصة الاستراتيجية دون ثلاثة أرباع حصتها في الشركة

    /// <summary>هامش كل فئة في الشركة بسعر القائمة (مجمل الربح ÷ الإجمالي %)، ومتوسط الشركة.</summary>
    public static (IReadOnlyDictionary<string, decimal> Margins, decimal Average) CompanyMargins(IReadOnlyList<CategoryFigures> company)
    {
        var margins = company.Where(c => c.GrossSales > 0).ToDictionary(c => c.Category, c => Pct(c.GrossSales - c.Cogs, c.GrossSales));
        var total = company.Sum(c => c.GrossSales);
        return (margins, Pct(total - company.Sum(c => c.Cogs), total));
    }

    public static MixAssessment Assess(IReadOnlyList<CategoryFigures> partner, IReadOnlyList<CategoryFigures> company)
    {
        var (margins, average) = CompanyMargins(company);
        var companyTotal = company.Sum(c => c.GrossSales);
        var gross = partner.Sum(c => c.GrossSales);
        var net = partner.Sum(c => c.NetSales);
        var actual = Pct(net - partner.Sum(c => c.Cogs), net);
        if (gross <= 0 || companyTotal <= 0)
        {
            return new MixAssessment(gross, net, actual, 0, average, 0, 0, 0, MixVerdict.Balanced, [], []);
        }

        var categories = partner.Where(c => c.GrossSales > 0)
            .Select(c =>
            {
                var margin = margins.GetValueOrDefault(c.Category, Pct(c.GrossSales - c.Cogs, c.GrossSales));
                var companyShare = company.Where(x => x.Category == c.Category).Sum(x => x.GrossSales) / companyTotal;
                return new CategoryMixShare(c.Category, Round(c.GrossSales / gross * 100), Round(companyShare * 100), Round(margin), margin > average, c.GrossSales);
            })
            .OrderByDescending(c => c.Share)
            .ToList();

        var mixMargin = partner.Where(c => c.GrossSales > 0).Sum(c => c.GrossSales / gross * margins.GetValueOrDefault(c.Category, Pct(c.GrossSales - c.Cogs, c.GrossSales)));
        var strategic = categories.Where(c => c.Strategic).Sum(c => c.Share);
        var companyStrategic = company.Where(c => c.GrossSales > 0 && margins.GetValueOrDefault(c.Category) > average).Sum(c => c.GrossSales) / companyTotal * 100;
        var gap = average - mixMargin;
        var loss = Math.Max(0, gap) / 100 * gross;

        var verdict = gap >= PullGap && strategic < companyStrategic * StrategicRatio ? MixVerdict.LowMarginPull
            : gap >= WatchGap || strategic < companyStrategic * 0.9m ? MixVerdict.Watch
            : MixVerdict.Balanced;

        var reasons = new List<string>();
        if (verdict != MixVerdict.Balanced)
        {
            reasons.Add($"{N1(100 - strategic)}% من مسحوباته أصناف دون متوسط هامش الشركة ({N1(average)}%)، والاستراتيجية {N1(strategic)}% فقط مقابل {N1(companyStrategic)}% في مبيعات الشركة");
            if (gap > 0)
            {
                reasons.Add($"مزيجه يخفض الهامش {N1(gap)} نقطة: {N(loss)} من مجمل الربح تضيع بسبب الأصناف التي يختارها وحدها (قبل الخصم التجاري)");
            }

            var heaviest = categories.Where(c => !c.Strategic).OrderByDescending(c => c.Share - c.CompanyShare).FirstOrDefault();
            if (heaviest is not null && heaviest.Share > heaviest.CompanyShare)
            {
                reasons.Add($"أكبر انحراف: {heaviest.Category} {N1(heaviest.Share)}% من مسحوباته (الشركة {N1(heaviest.CompanyShare)}%) بهامش {N1(heaviest.Margin)}%");
            }

            var neglected = categories.Where(c => c.Strategic).OrderBy(c => c.Share - c.CompanyShare).FirstOrDefault()
                ?? company.Where(c => margins.GetValueOrDefault(c.Category) > average && partner.All(p => p.Category != c.Category))
                    .Select(c => new CategoryMixShare(c.Category, 0, Round(c.GrossSales / companyTotal * 100), Round(margins[c.Category]), true, 0)).FirstOrDefault();
            if (neglected is not null && neglected.Share < neglected.CompanyShare)
            {
                reasons.Add($"يهمل {neglected.Category} عالية الهامش ({N1(neglected.Margin)}%): {N1(neglected.Share)}% من مسحوباته مقابل {N1(neglected.CompanyShare)}% في الشركة");
            }
        }

        return new MixAssessment(Round(gross), Round(net), actual, Round(mixMargin), average, Math.Round(loss, 0), Round(strategic), Round(companyStrategic), verdict, reasons, categories);
    }

    private static decimal Pct(decimal part, decimal whole) => whole == 0 ? 0 : Math.Round(part / whole * 100, 2);

    private static decimal Round(decimal v) => Math.Round(v, 2);

    private static string N(decimal v) => Math.Round(v).ToString("#,0", CultureInfo.InvariantCulture);

    private static string N1(decimal v) => v.ToString("0.#", CultureInfo.InvariantCulture);
}
