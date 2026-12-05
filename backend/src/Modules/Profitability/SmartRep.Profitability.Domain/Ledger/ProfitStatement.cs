using System.Globalization;

namespace SmartRep.Profitability.Domain.Ledger;

/// <summary>
/// سلسلة صافي الربح (القسم 3.3.5) لأي مجموعة قيود: عملية واحدة، أو مندوب، أو عميل، أو الشركة كلها.
/// القيم موقّعة كما في الدفتر: الإيراد موجب والتكلفة سالبة، والمجاميع المرحلية ناتج جمعها.
/// </summary>
public sealed record ProfitStatement(
    decimal GrossSales,
    decimal Discounts,
    decimal Returns,
    decimal NetSales,
    decimal Cogs,
    decimal GrossProfit,
    decimal Fuel,
    decimal Depreciation,
    decimal TimeCost,
    decimal FieldEstimate,
    decimal CreditCost,
    decimal Contribution,
    decimal FixedCost,
    decimal Structural,
    decimal Commission,
    decimal NetProfit,
    decimal TradeDiscount = 0,
    decimal Incentive = 0,
    decimal Transport = 0,
    decimal Promotion = 0,
    decimal Supervision = 0,
    decimal Management = 0,
    decimal RegionSupport = 0)
{
    public static readonly ProfitStatement Empty = From([]);

    public decimal GrossMargin => Percent(GrossProfit, NetSales);

    public decimal NetMargin => Percent(NetProfit, NetSales);

    /// <summary>تكلفة خدمة العميل/المبيعات بعد البضاعة: الميدان والوقت والائتمان والثابتة والهيكلية والعمولة (موجبة).</summary>
    public decimal CostToServe => -(Fuel + Depreciation + TimeCost + FieldEstimate + CreditCost + FixedCost + Structural + Commission + Incentive + Transport + Promotion);

    public static ProfitStatement From(IEnumerable<(ProfitComponent Component, decimal Amount)> amounts)
    {
        var sums = new Dictionary<ProfitComponent, decimal>();
        foreach (var (component, amount) in amounts)
        {
            sums[component] = sums.GetValueOrDefault(component) + amount;
        }

        decimal S(ProfitComponent c) => sums.GetValueOrDefault(c);

        var gross = S(ProfitComponent.GrossSales);
        var discounts = S(ProfitComponent.Discount);
        var trade = S(ProfitComponent.TradeDiscount);
        var returns = S(ProfitComponent.ReturnedSales);
        var net = gross + discounts + trade + returns;
        var cogs = S(ProfitComponent.Cogs) + S(ProfitComponent.ReturnedCogs);
        var grossProfit = net + cogs;
        var fuel = S(ProfitComponent.Fuel);
        var depreciation = S(ProfitComponent.Depreciation);
        var time = S(ProfitComponent.TimeCost);
        var estimate = S(ProfitComponent.FieldEstimate);
        var credit = S(ProfitComponent.CreditCost);
        var incentive = S(ProfitComponent.Incentive);
        var transport = S(ProfitComponent.Transport);
        var promotion = S(ProfitComponent.Promotion);
        var contribution = grossProfit + fuel + depreciation + time + estimate + credit + incentive + transport + promotion;
        var fixedCost = S(ProfitComponent.FixedCost);
        var supervision = S(ProfitComponent.StructuralShare);
        var management = S(ProfitComponent.ManagementShare);
        var region = S(ProfitComponent.RegionSupport);
        var structural = supervision + management + region;
        var commission = S(ProfitComponent.Commission);
        return new ProfitStatement(
            gross, discounts, returns, net, cogs, grossProfit, fuel, depreciation, time, estimate, credit, contribution,
            fixedCost, structural, commission, contribution + fixedCost + structural + commission, trade, incentive, transport, promotion,
            supervision, management, region);
    }

    private static decimal Percent(decimal part, decimal whole) => whole == 0 ? 0 : Math.Round(part / whole * 100, 1);
}

/// <summary>أسماء مكوّنات الربحية بالعربية (للأسباب والتفصيل).</summary>
public static class ProfitComponents
{
    public static string Name(ProfitComponent component) => component switch
    {
        ProfitComponent.GrossSales => "إجمالي المبيعات",
        ProfitComponent.Discount => "الخصومات",
        ProfitComponent.ReturnedSales => "المرتجعات",
        ProfitComponent.Cogs => "تكلفة البضاعة",
        ProfitComponent.ReturnedCogs => "تكلفة البضاعة المرتجعة",
        ProfitComponent.Fuel => "الوقود",
        ProfitComponent.Depreciation => "إهلاك المركبة",
        ProfitComponent.TimeCost => "وقت المندوب",
        ProfitComponent.CreditCost => "تكلفة الائتمان",
        ProfitComponent.FixedCost => "الحصة الثابتة",
        ProfitComponent.StructuralShare => "حصة المشرف المباشر",
        ProfitComponent.ManagementShare => "حصة مدير المبيعات",
        ProfitComponent.RegionSupport => "الدعم التشغيلي للمنطقة",
        ProfitComponent.Commission => "العمولة",
        ProfitComponent.FieldEstimate => "تقدير ميداني",
        ProfitComponent.TradeDiscount => "الخصم التجاري",
        ProfitComponent.Incentive => "الحوافز الكمية",
        ProfitComponent.Transport => "النقل والشحن",
        ProfitComponent.Promotion => "الترويج",
        _ => component.ToString(),
    };

    /// <summary>
    /// أسباب خسارة عملية بلغة المدير (BR-18): لماذا خسرت هذه الفاتورة؟ الهامش المجمل، والخصم،
    /// وتكلفة خدمتها مقارنة بما حققته. تُحفظ مع الإنذار فتبقى كما كانت لحظة وقوعه. لا تذكر التكلفة ولا مجمل الربح
    /// (الصافي ناقص التكلفة) رقماً (F3.13)، فلا يُستخرج منها ما لا يملكه قارئها.
    /// </summary>
    public static string LossReasons(ProfitStatement s)
    {
        static string N(decimal v) => Math.Round(v).ToString("#,0", CultureInfo.InvariantCulture);
        var reasons = new List<string>();
        if (s.GrossProfit <= 0)
        {
            reasons.Add("البيع دون التكلفة");
        }
        else if (s.GrossMargin < 12)
        {
            reasons.Add($"هامش مجمل {s.GrossMargin.ToString("0.#", CultureInfo.InvariantCulture)}% فقط");
        }

        if (s.TradeDiscount < 0 && s.GrossSales > 0)
        {
            var pct = Math.Round(-s.TradeDiscount / s.GrossSales * 100, 1);
            reasons.Add($"خصم تجاري {pct.ToString("0.#", CultureInfo.InvariantCulture)}% ({N(-s.TradeDiscount)})");
        }

        if (s.Discounts < 0 && s.GrossSales > 0)
        {
            var pct = Math.Round(-s.Discounts / s.GrossSales * 100, 1);
            reasons.Add($"خصم {pct.ToString("0.#", CultureInfo.InvariantCulture)}% ({N(-s.Discounts)})");
        }

        if (s.CreditCost < 0)
        {
            reasons.Add($"بيع آجل: تكلفة ائتمان {N(-s.CreditCost)}");
        }

        if (s.CostToServe > Math.Max(0, s.GrossProfit))
        {
            reasons.Add($"تكلفة الخدمة {N(s.CostToServe)} تتجاوز مجمل الربح");
        }

        return reasons.Count == 0 ? "صافي الربح سالب بعد تحميل التكاليف" : string.Join(" · ", reasons);
    }
}
