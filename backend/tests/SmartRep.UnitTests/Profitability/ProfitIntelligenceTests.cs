using SmartRep.Profitability.Domain.Analysis;
using SmartRep.Profitability.Domain.Costs;
using SmartRep.Profitability.Domain.Ledger;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.UnitTests.Profitability;

/// <summary>
/// ذكاء المنصة فوق المحرك: الهيكل الإداري المفصّل، وتآكل ربحية الدين المتأخر يومياً، وعمولة إدارة حساب الشريك،
/// ونقطة التحول إلى الخسارة والنمط الخفي في التنبؤ، وكشف حقيقة هوامش الشركاء — كلها بأرقام يمكن التحقق منها يدوياً.
/// </summary>
public sealed class ProfitIntelligenceTests
{
    private static readonly ParameterSet Defaults = new(new Dictionary<string, (Guid, decimal)>());

    // ---------- الهيكل الإداري: المشرف + المدير + دعم المنطقة ----------

    [Fact]
    public void Trip_SplitsHierarchyIntoThreeShares_WithTheSameTotal()
    {
        var trip = ProfitEngine.ForTrip(40, Defaults);

        trip.Hierarchy.Select(h => h.Component).ShouldBe([ProfitComponent.StructuralShare, ProfitComponent.ManagementShare, ProfitComponent.RegionSupport]);
        trip.Hierarchy[0].Amount.ShouldBe(90_000m / 26, 0.01m); // المشرف المباشر
        trip.Hierarchy[1].Amount.ShouldBe(45_000m / 26, 0.01m); // مدير المبيعات
        trip.Hierarchy[2].Amount.ShouldBe(25_000m / 26, 0.01m); // دعم المنطقة
        trip.Structural.ShouldBe(160_000m / 26, 0.01m);
    }

    [Fact]
    public void Statement_StructuralIsTheSumOfTheHierarchy_AndKeepsEachShare()
    {
        var s = ProfitStatement.From(
        [
            (ProfitComponent.GrossSales, 100_000m), (ProfitComponent.Cogs, -70_000m),
            (ProfitComponent.StructuralShare, -3_000m), (ProfitComponent.ManagementShare, -1_500m), (ProfitComponent.RegionSupport, -500m),
        ]);

        s.Structural.ShouldBe(-5_000);
        s.Supervision.ShouldBe(-3_000);
        s.Management.ShouldBe(-1_500);
        s.RegionSupport.ShouldBe(-500);
        s.NetProfit.ShouldBe(25_000);
    }

    // ---------- الدين المتأخر يتآكل يومياً ----------

    [Fact]
    public void OverdueCarry_ChargesTheBalanceForEachLateDay()
    {
        ProfitEngine.OverdueCarry(1_000_000, 10, 18).ShouldBe(4_931.51m); // 1,000,000 × 18% × 10 ÷ 365
        ProfitEngine.OverdueCarry(1_000_000, 0, 18).ShouldBe(0);
        ProfitEngine.OverdueCarry(0, 10, 18).ShouldBe(0);
    }

    [Theory]
    [InlineData(50, 0, 3_600)]   // تأخر 20 يوماً ولا تحميل يومي سابق: تُحمَّل كلها عند التحصيل
    [InlineData(50, 15, 900)]    // حُمّل منها 15 يوماً ليلاً: يبقى 5 أيام فقط (لا ازدواج)
    [InlineData(40, 15, -900)]   // تحصيل بتاريخ يسبق آخر تحميل: يُرد ما حُمّل زائداً
    [InlineData(20, 0, -1_800)]  // سداد قبل الأجل بـ 10 أيام: وفر تمويل
    public void CreditTrueUp_ExcludesDaysAlreadyAccrued(int actualDays, int accruedLateDays, decimal expected)
    {
        ProfitEngine.CreditTrueUp(365_000, actualDays, 30, 18, accruedLateDays).ShouldBe(expected);
    }

    // ---------- الشريك: عمولة إدارة الحساب والمنطقة ----------

    [Fact]
    public void PartnerOrder_BooksAccountCommission_AndItsReturnReversesIt()
    {
        var partner = new PartnerFact(Guid.NewGuid(), "موزع", "Distributor", null);
        var line = new ChannelLineFact(Guid.NewGuid(), "زيت", "زيوت", 100, 1_000_000, 100_000, 900_000, 800_000);
        var order = new PartnerOrderPostedEvent(Guid.NewGuid(), "PO-1", Guid.NewGuid(), Guid.NewGuid(), partner, new DateOnly(2026, 10, 1), 0, 900_000, [line], []);

        var drafts = ProfitEngine.ForPartnerOrder(order, Defaults);
        drafts.Where(d => d.Component == ProfitComponent.Commission).Sum(d => d.Amount).ShouldBe(-9_000); // 900,000 × 1%

        var ret = new PartnerReturnPostedEvent(Guid.NewGuid(), "PR-1", order.OrderId, "PO-1", order.CompanyId, order.BranchId, partner, order.Date,
            [line with { Quantity = 10, Gross = 100_000, TradeDiscount = 10_000, Net = 90_000, Cost = 80_000 }], []);
        ProfitEngine.ForPartnerReturn(ret, Defaults).Where(d => d.Component == ProfitComponent.Commission).Sum(d => d.Amount).ShouldBe(900);
    }

    // ---------- التنبؤ: نقطة التحول والنمط الخفي ----------

    private static List<PeriodFigures> Weeks(Func<int, decimal> sales, Func<int, decimal> grossMargin, Func<int, decimal> profit, Func<int, decimal>? field = null) =>
        Enumerable.Range(0, 8).Select(i =>
        {
            var net = sales(i);
            var gp = net * grossMargin(i);
            return new PeriodFigures(new DateOnly(2026, 8, 3).AddDays(i * 7), net, net, gp, gp - profit(i), 0, 0, profit(i), field?.Invoke(i) ?? 0);
        }).ToList();

    [Fact]
    public void Forecast_PredictsTheDayTheRepTurnsToLoss_WithinTheHorizon()
    {
        // ربح أسبوعي يهبط 10,000 كل أسبوع من 100,000 إلى 30,000: الاتجاه يعبر الصفر بعد 2.5 أسبوع من نهاية الفترة
        var outcome = Forecaster.Assess(Weeks(_ => 1_000_000, _ => 0.25m, i => 100_000 - i * 10_000), 30, sufficient: true);

        outcome.DaysToLoss.ShouldBe(18);
        outcome.Status.ShouldBe(ForecastStatus.AtRisk); // ما زال رابحاً الآن، لكنه سيتحول خلال فترة التنبؤ
        outcome.Causes[0].ShouldContain("يتحول من الربح إلى خسارة تشغيلية صافية خلال 18 يوماً");
        outcome.Causes[0].ShouldContain("آخر 56 يوماً");
    }

    [Fact]
    public void Forecast_NoTurn_WhenProfitIsRising()
    {
        var outcome = Forecaster.Assess(Weeks(_ => 1_000_000, _ => 0.25m, i => 50_000 + i * 5_000), 30, sufficient: true);

        outcome.DaysToLoss.ShouldBeNull();
        outcome.Status.ShouldBe(ForecastStatus.Improving);
    }

    [Fact]
    public void Forecast_DetectsTheHiddenPattern_SalesRiseWhileMarginAndFieldCostsWorsen()
    {
        // المبيعات تتصاعد 50,000 أسبوعياً، والهامش يهبط نقطة كل أسبوع، والوقود والإهلاك يرتفعان من المبيعات
        var outcome = Forecaster.Assess(
            Weeks(i => 1_000_000 + i * 50_000, i => 0.25m - i * 0.01m, i => 60_000 - i * 6_000, i => (1_000_000 + i * 50_000) * (0.03m + i * 0.004m)),
            30, sufficient: true);

        outcome.Pattern.ShouldNotBeNull();
        outcome.Pattern.ShouldContain("تتصاعد ظاهرياً");
        outcome.Pattern.ShouldContain("الهامش المجمل يتراجع");
        outcome.Pattern.ShouldContain("الوقود والإهلاك");
        outcome.Indicators.ShouldContain(i => i.Key == "field" && i.Worsening);
    }

    // ---------- كشف حقيقة هوامش الشركاء ----------

    private static readonly CategoryFigures[] Company =
    [
        new("استراتيجية", 500_000, 300_000, 500_000), // هامش 40%
        new("سريعة الدوران", 500_000, 450_000, 500_000), // هامش 10%
    ];

    [Fact]
    public void Mix_FlagsThePartnerWhoPullsLowMarginItems_AndPricesTheLoss()
    {
        var partner = new[] { new CategoryFigures("استراتيجية", 100_000, 60_000, 90_000), new CategoryFigures("سريعة الدوران", 900_000, 810_000, 810_000) };

        var a = MixAnalysis.Assess(partner, Company);

        a.BenchmarkMargin.ShouldBe(25);       // متوسط الشركة
        a.MixMargin.ShouldBe(13);             // 10% × 40 + 90% × 10
        a.MixLoss.ShouldBe(120_000);          // 12 نقطة × 1,000,000
        a.StrategicShare.ShouldBe(10);
        a.CompanyStrategicShare.ShouldBe(50);
        a.Verdict.ShouldBe(MixVerdict.LowMarginPull);
        a.Reasons.ShouldContain(r => r.Contains("يهمل استراتيجية"));
    }

    [Fact]
    public void Mix_BalancedPartner_IsNotFlagged()
    {
        var partner = new[] { new CategoryFigures("استراتيجية", 500_000, 300_000, 450_000), new CategoryFigures("سريعة الدوران", 500_000, 450_000, 450_000) };

        var a = MixAnalysis.Assess(partner, Company);

        a.Verdict.ShouldBe(MixVerdict.Balanced);
        a.MixLoss.ShouldBe(0);
        a.Reasons.ShouldBeEmpty();
    }
}
