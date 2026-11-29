using SmartRep.Profitability.Domain.Analysis;

namespace SmartRep.UnitTests.Profitability;

/// <summary>
/// كشف تحايل الأهداف (FR-28): كل حالة بأرقام يمكن التحقق منها يدوياً. المرجع: فئة «حلويات» بهامش 20%،
/// وفئة «ألبان» بهامش 10% (صنفان: 12% و8% بمبيعات متساوية)، فهامش الشركة 13.33%.
/// </summary>
public sealed class TargetIntegrityTests
{
    private static readonly Guid Sweets = Guid.NewGuid();
    private static readonly Guid MilkRich = Guid.NewGuid();
    private static readonly Guid MilkCheap = Guid.NewGuid();

    private static readonly MarginBenchmark Company = MarginBenchmark.From(
    [
        new("حلويات", Sweets, Fig(1_000_000, 0.20m)),
        new("ألبان", MilkRich, Fig(1_000_000, 0.12m)),
        new("ألبان", MilkCheap, Fig(1_000_000, 0.08m)),
    ]);

    // هدف بمزيج متساوٍ: هامشه المتوقع (20% + 10%) ÷ 2 = 15%
    private static readonly TargetMixLine[] Even = [new("حلويات", 500_000), new("ألبان", 500_000)];

    /// <summary>أرقام صافٍ بهامش وخصم معلومين.</summary>
    private static SalesFigures Fig(decimal net, decimal margin, decimal discountRate = 0)
    {
        var gross = net / (1 - discountRate);
        return new SalesFigures(gross, -(gross - net), net, net * margin);
    }

    private static TargetAssessment Assess(IReadOnlyList<TargetMixLine> target, bool approved, params ProductSales[] sales) =>
        TargetIntegrity.Assess(target, approved, sales, Company, elapsed: 1, isCurrent: false);

    [Fact]
    public void ReachingCashTarget_WithCheapCategory_IsGaming()
    {
        // بلغ المليون بـ 300 ألف حلويات و700 ألف ألبان: إنجاز المزيج (300 + 500) ÷ 1000 = 80%
        var a = Assess(Even, true,
            new("حلويات", Sweets, Fig(300_000, 0.20m)),
            new("ألبان", MilkRich, Fig(350_000, 0.12m)),
            new("ألبان", MilkCheap, Fig(350_000, 0.08m)));

        a.CashAchievement.ShouldBe(100);
        a.MixAchievement.ShouldBe(80);
        a.Gap.ShouldBe(20);
        a.ExpectedMargin.ShouldBe(15);
        a.MixMargin.ShouldBe(13); // (300×20% + 700×10%) ÷ 1000
        a.MixLoss.ShouldBe(20_000); // (15% − 13%) × 1,000,000
        a.Verdict.ShouldBe(TargetVerdicts.Gaming);
        a.Reasons[0].ShouldContain("80% فقط من مزيج المنتجات");
        a.Reasons.ShouldContain(r => r.Contains("«حلويات» (هامش 20%) عند 60% فقط"));
    }

    [Fact]
    public void ExceedingEveryCategory_IsNotGaming_EvenIfExtraSalesAreCheaper()
    {
        var a = Assess([new("حلويات", 200_000), new("ألبان", 200_000)], true,
            new("حلويات", Sweets, Fig(300_000, 0.20m)),
            new("ألبان", MilkRich, Fig(350_000, 0.12m)),
            new("ألبان", MilkCheap, Fig(350_000, 0.08m)));

        a.CashAchievement.ShouldBe(250);
        a.MixAchievement.ShouldBe(100);
        a.Gap.ShouldBe(0); // الفجوة من الإنجاز النقدي بسقف 100%
        a.Verdict.ShouldBe(TargetVerdicts.Balanced);
        a.Reasons.ShouldContain(r => r.Contains("يستحق مراجعة طريقة وضعه"));
    }

    [Fact]
    public void CheapItemsInsideCategory_IsGaming_ThoughCategoryMixIsMet()
    {
        // كل فئة بلغت هدفها، لكن الألبان كلها من الصنف الرخيص (8% بدل 10% للفئة)
        var a = Assess(Even, true,
            new("حلويات", Sweets, Fig(500_000, 0.20m)),
            new("ألبان", MilkCheap, Fig(500_000, 0.08m)));

        a.MixAchievement.ShouldBe(100);
        a.MixMargin.ShouldBe(15);
        a.ItemMargin.ShouldBe(14); // (100,000 + 40,000) ÷ 1,000,000
        a.ItemLoss.ShouldBe(10_000);
        a.Verdict.ShouldBe(TargetVerdicts.Gaming);
    }

    [Fact]
    public void HigherDiscount_IsDiscounting_WithPriceLoss()
    {
        // المزيج مطابق للهدف، لكن خصمه 3% (الشركة بلا خصم) فهامشه المحقق 13% بدل 15%
        var a = Assess(Even, true,
            new("حلويات", Sweets, Fig(500_000, 0.18m, 0.03m)),
            new("ألبان", MilkRich, Fig(250_000, 0.10m, 0.03m)),
            new("ألبان", MilkCheap, Fig(250_000, 0.06m, 0.03m)));

        a.ItemMargin.ShouldBe(15);
        a.RealizedMargin.ShouldBe(13);
        a.PriceLoss.ShouldBe(20_000);
        a.DiscountRate.ShouldBe(3);
        a.Verdict.ShouldBe(TargetVerdicts.Discounting);
    }

    [Fact]
    public void UnapprovedTarget_IsNeverJudgedAsGaming()
    {
        var a = Assess(Even, false,
            new("حلويات", Sweets, Fig(300_000, 0.20m)),
            new("ألبان", MilkRich, Fig(350_000, 0.12m)),
            new("ألبان", MilkCheap, Fig(350_000, 0.08m)));

        a.Verdict.ShouldBe(TargetVerdicts.Watch);
        a.Reasons.ShouldContain("الهدف غير معتمد بعد");
    }

    [Fact]
    public void BelowTarget_IsBehind()
    {
        var a = Assess(Even, true, new("حلويات", Sweets, Fig(300_000, 0.20m)), new("ألبان", MilkRich, Fig(200_000, 0.12m)));

        a.CashAchievement.ShouldBe(50);
        a.Verdict.ShouldBe(TargetVerdicts.Behind);
    }

    [Fact]
    public void CurrentMonth_IsMeasuredAgainstPace()
    {
        // نصف الشهر مضى: 500 ألف بمزيج الهدف = 100% من الوتيرة
        var a = TargetIntegrity.Assess(Even, true,
            [new("حلويات", Sweets, Fig(250_000, 0.20m)), new("ألبان", MilkRich, Fig(125_000, 0.12m)), new("ألبان", MilkCheap, Fig(125_000, 0.08m))],
            Company, elapsed: 0.5m, isCurrent: true);

        a.CashAchievement.ShouldBe(100);
        a.MixAchievement.ShouldBe(100);
        a.Verdict.ShouldBe(TargetVerdicts.Balanced);
        a.Reasons[0].ShouldContain("بوتيرة اليوم");
    }

    [Fact]
    public void MarginBridge_Reconciles_ExpectedToRealized()
    {
        // (هامش الهدف − الهامش المحقق) × المبيعات = أثر الفئات + أثر الأصناف + أثر السعر
        var a = Assess(Even, true,
            new("حلويات", Sweets, Fig(400_000, 0.17m, 0.02m)),
            new("ألبان", MilkRich, Fig(100_000, 0.11m)),
            new("ألبان", MilkCheap, Fig(550_000, 0.075m, 0.01m)));

        var bridge = (a.ExpectedMargin - a.RealizedMargin) / 100 * a.Actual;
        (a.MixLoss + a.ItemLoss + a.PriceLoss).ShouldBe(bridge, tolerance: a.Actual * 0.001m); // تقريب الهوامش لعُشر نقطة
    }
}
