using SmartRep.Profitability.Domain;
using SmartRep.Profitability.Domain.Costs;
using SmartRep.Profitability.Domain.Ledger;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.UnitTests.Profitability;

/// <summary>
/// محرك التكلفة (FR-24) وسلسلة صافي الربح (القسم 3.3.5): كل قاعدة احتساب تُختبر بأرقام يمكن التحقق منها يدوياً.
/// </summary>
public sealed class ProfitEngineTests
{
    private static readonly ParameterSet Defaults = new(new Dictionary<string, (Guid, decimal)>());

    private static readonly SaleLineFact Milk = new(Guid.NewGuid(), "حليب", "ألبان", 10, 100_000, 5_000, 95_000, 70_000);
    private static readonly SaleLineFact Rice = new(Guid.NewGuid(), "أرز", "مواد غذائية", 5, 100_000, 0, 100_000, 75_000);

    private static InvoicePostedEvent Invoice(bool credit, int termDays, params SaleLineFact[] lines) => new(
        Guid.NewGuid(), "INV-HQ-2026-000001", Guid.NewGuid(), Guid.NewGuid(), null, Guid.NewGuid(), "أحمد", Guid.NewGuid(), "بقالة",
        new DateOnly(2026, 10, 10), credit, termDays, lines.Sum(l => l.Net) * 1.05m, Guid.NewGuid(), Guid.NewGuid(), lines);

    private static decimal Sum(IEnumerable<EntryDraft> drafts, ProfitComponent component) =>
        drafts.Where(d => d.Component == component).Sum(d => d.Amount);

    [Fact]
    public void CashInvoice_BooksRevenueDiscountCogsAndCommission_WithoutCreditCost()
    {
        var drafts = ProfitEngine.ForInvoice(Invoice(false, 0, Milk, Rice), Defaults, chargeVisitEstimate: false);

        Sum(drafts, ProfitComponent.GrossSales).ShouldBe(200_000);
        Sum(drafts, ProfitComponent.Discount).ShouldBe(-5_000);
        Sum(drafts, ProfitComponent.Cogs).ShouldBe(-145_000); // BR-15: التكلفة المثبّتة على السطر
        Sum(drafts, ProfitComponent.Commission).ShouldBe(-2_925); // 195,000 × 1.5%
        drafts.ShouldNotContain(d => d.Component == ProfitComponent.CreditCost);
        drafts.ShouldNotContain(d => d.Component == ProfitComponent.FieldEstimate);

        // العمولة موزعة على الأسطر بنسبة الصافي: 95/195 و100/195
        drafts.Where(d => d.Component == ProfitComponent.Commission).Select(d => d.Amount).ShouldBe([-1_425m, -1_500m], ignoreOrder: true);
    }

    [Fact]
    public void CreditInvoice_ChargesCapitalCost_ForTheTermDays()
    {
        var invoice = Invoice(true, 30, Rice); // الإجمالي مع الضريبة 105,000
        var drafts = ProfitEngine.ForInvoice(invoice, Defaults, false);

        // 105,000 × 18% × 30 ÷ 365 = 1,553.42
        Sum(drafts, ProfitComponent.CreditCost).ShouldBe(-1_553.42m, 0.01m);
        drafts.Single(d => d.Component == ProfitComponent.CreditCost).Basis!.ShouldContain("30 يوماً");
    }

    [Fact]
    public void VisitEstimate_FollowsTheCostModel_WithDefaultParameters()
    {
        var (amount, basis) = ProfitEngine.VisitEstimate(Defaults);

        // وقود 3×12/100×1,200=432 + إهلاك 3×85=255 + وقت 20/60×1,600=533.33
        // + ثابتة 450,000/26/8=2,163.46 + هيكلية 160,000/26/8=769.23
        amount.ShouldBe(4_153.02m, 0.01m);
        basis.ShouldContain("وقود 432");

        var drafts = ProfitEngine.ForInvoice(Invoice(false, 0, Milk, Rice), Defaults, chargeVisitEstimate: true);
        Sum(drafts, ProfitComponent.FieldEstimate).ShouldBe(-amount, 0.0001m);
    }

    [Fact]
    public void Return_ReversesNetRevenueCostAndCommission_AtOriginalValues()
    {
        var line = new SaleLineFact(Milk.ProductId, "حليب", "ألبان", 2, 20_000, 1_000, 19_000, 14_000);
        var ret = new ReturnPostedEvent(
            Guid.NewGuid(), "RET-1", Guid.NewGuid(), "INV-1", Guid.NewGuid(), Guid.NewGuid(), null, Guid.NewGuid(), "أحمد", Guid.NewGuid(), "بقالة",
            new DateOnly(2026, 10, 10), [line]);

        var drafts = ProfitEngine.ForReturn(ret, Defaults);

        Sum(drafts, ProfitComponent.ReturnedSales).ShouldBe(-19_000);
        Sum(drafts, ProfitComponent.ReturnedCogs).ShouldBe(14_000);
        Sum(drafts, ProfitComponent.Commission).ShouldBe(285); // عكس 1.5% من 19,000
    }

    [Theory]
    [InlineData("100", new[] { 1.0, 1.0, 1.0 })]
    [InlineData("1000.01", new[] { 3.0, 7.0 })]
    [InlineData("17307.69", new[] { 95_000.0, 100_000.0, 1.0 })]
    [InlineData("50", new[] { 0.0, 0.0 })]
    public void Allocate_SplitsByWeight_AndSumsExactly(string total, double[] weights)
    {
        var amount = decimal.Parse(total, System.Globalization.CultureInfo.InvariantCulture);
        var parts = ProfitEngine.Allocate(weights.Select(w => (decimal)w).ToList(), amount);

        parts.Length.ShouldBe(weights.Length);
        parts.Sum().ShouldBe(amount);
    }

    [Fact]
    public void Trip_ActualCosts_UseDistanceAndMonthlyShares()
    {
        var trip = ProfitEngine.ForTrip(40, Defaults);

        trip.Fuel.ShouldBe(5_760); // 40 كم × 12/100 × 1,200
        trip.Depreciation.ShouldBe(3_400);
        trip.Fixed.ShouldBe(17_307.69m, 0.01m); // 450,000 ÷ 26
        trip.Structural.ShouldBe(6_153.85m, 0.01m);
        ProfitEngine.TimeCost(45, Defaults).ShouldBe(1_200);
    }

    [Theory]
    [InlineData(45, 45, false)]
    [InlineData(180, 180, false)]
    [InlineData(768, 180, true)] // زيارة نُسي إغلاقها 12.8 ساعة: يُحمَّل الحد المعقول لا اليوم كله
    [InlineData(-5, 0, false)]
    public void VisitTime_IsCappedAtTheReasonableMaximum(int actual, int billable, bool capped)
    {
        var (minutes, wasCapped) = ProfitEngine.BillableMinutes(actual, Defaults);

        minutes.ShouldBe(billable);
        wasCapped.ShouldBe(capped);
    }

    [Fact]
    public void Statement_BuildsTheNetProfitChain()
    {
        var s = ProfitStatement.From(
        [
            (ProfitComponent.GrossSales, 200_000m), (ProfitComponent.Discount, -5_000m), (ProfitComponent.ReturnedSales, -19_000m),
            (ProfitComponent.Cogs, -145_000m), (ProfitComponent.ReturnedCogs, 14_000m), (ProfitComponent.Fuel, -1_000m),
            (ProfitComponent.TimeCost, -500m), (ProfitComponent.CreditCost, -1_500m), (ProfitComponent.FixedCost, -2_000m),
            (ProfitComponent.StructuralShare, -1_000m), (ProfitComponent.Commission, -2_640m),
        ]);

        s.NetSales.ShouldBe(176_000);
        s.GrossProfit.ShouldBe(45_000);
        s.Contribution.ShouldBe(42_000);
        s.NetProfit.ShouldBe(36_360);
        s.GrossMargin.ShouldBe(25.6m);
        s.CostToServe.ShouldBe(8_640);
    }

    [Fact]
    public void LossReasons_ExplainWhyTheSaleLostMoney()
    {
        // بيع صغير بخصم: مجمل ربح 1,100 لا يغطي تكلفة زيارة كاملة
        var s = ProfitStatement.From(
        [
            (ProfitComponent.GrossSales, 20_000m), (ProfitComponent.Discount, -1_500m), (ProfitComponent.Cogs, -17_400m),
            (ProfitComponent.FieldEstimate, -4_153m), (ProfitComponent.Commission, -278m),
        ]);

        s.NetProfit.ShouldBeLessThan(0);
        var reasons = ProfitComponents.LossReasons(s);
        reasons.ShouldContain("هامش مجمل 5.9%");
        reasons.ShouldContain("خصم 7.5%");
        reasons.ShouldContain("تكلفة الخدمة 4,431 تتجاوز مجمل الربح");

        // F3.13: الإنذار لا يذكر التكلفة ولا مجمل الربح (الصافي ناقص التكلفة)، فلا تُستخرج منه التكلفة
        reasons.ShouldNotContain("1,100");
        reasons.ShouldNotContain("17,400");
    }

    [Fact]
    public void LossReasons_ForASaleBelowCost_NameTheCauseWithoutTheCostFigure()
    {
        var s = ProfitStatement.From([(ProfitComponent.GrossSales, 10_000m), (ProfitComponent.Cogs, -10_600m)]);

        var reasons = ProfitComponents.LossReasons(s);

        reasons.ShouldStartWith("البيع دون التكلفة");
        reasons.ShouldNotContain("600");
    }

    // ---------- قناة الموزعين والوكلاء (FR-26، الجدول 3-5) ----------

    private static PartnerOrderPostedEvent PartnerOrder(int termDays) => new(
        Guid.NewGuid(), "PO-HQ-2026-000001", Guid.NewGuid(), Guid.NewGuid(), new PartnerFact(Guid.NewGuid(), "مؤسسة الرواد", "Distributor", null),
        new DateOnly(2026, 10, 1), termDays, 139_500,
        [
            new ChannelLineFact(Guid.NewGuid(), "حليب", "ألبان", 100, 100_000, 7_000, 93_000, 85_000),
            new ChannelLineFact(Guid.NewGuid(), "أرز", "مواد غذائية", 50, 50_000, 3_500, 46_500, 40_000),
        ],
        []);

    [Fact]
    public void PartnerOrder_BooksListRevenue_TradeDiscount_Cogs_AndTermCredit()
    {
        var drafts = ProfitEngine.ForPartnerOrder(PartnerOrder(45), Defaults);

        Sum(drafts, ProfitComponent.GrossSales).ShouldBe(150_000);
        Sum(drafts, ProfitComponent.TradeDiscount).ShouldBe(-10_500); // 7% المتفق عليها
        Sum(drafts, ProfitComponent.Cogs).ShouldBe(-125_000);

        // 139,500 × 18% × 45 ÷ 365 = 3,095.75 (يُصحَّح عند التحصيل)
        Sum(drafts, ProfitComponent.CreditCost).ShouldBe(-3_095.75m, 0.01m);

        var s = ProfitStatement.From(drafts.Select(d => (d.Component, d.Amount)));
        s.NetSales.ShouldBe(139_500); // الخصم التجاري يخفّض صافي المبيعات
        s.GrossProfit.ShouldBe(14_500);
        s.TradeDiscount.ShouldBe(-10_500);
    }

    [Fact]
    public void PartnerOrder_OnCash_HasNoCreditCost()
    {
        ProfitEngine.ForPartnerOrder(PartnerOrder(0), Defaults).ShouldNotContain(d => d.Component == ProfitComponent.CreditCost);
    }

    [Theory]
    [InlineData(1_999, 0)]
    [InlineData(2_000, 0.5)]
    [InlineData(4_999, 0.5)]
    [InlineData(5_000, 1)]
    [InlineData(9_000, 1.5)]
    public void Incentive_UsesTheHighestTierReachedByMonthQuantity(int quantity, double percent)
    {
        IncentiveTierFact[] tiers = [new(5_000, 1), new(2_000, 0.5m), new(8_000, 1.5m)];

        var (due, pct) = ProfitEngine.IncentiveDue(quantity, 10_000_000, tiers);

        pct.ShouldBe((decimal)percent);
        due.ShouldBe(10_000_000 * (decimal)percent / 100);
    }

    [Theory]
    [InlineData(70, 45, 12_328.77)]  // تأخر 25 يوماً: 1,000,000 × 18% × 25 ÷ 365
    [InlineData(45, 45, 0)]
    [InlineData(30, 45, -7_397.26)] // سدّد قبل أجله بـ 15 يوماً: وفر
    public void CreditTrueUp_ChargesTheActualDebtDaysBeyondTheTerm(int actualDays, int termDays, double expected)
    {
        ProfitEngine.CreditTrueUp(1_000_000, actualDays, termDays, 18).ShouldBe((decimal)expected, 0.01m);
    }

    [Fact]
    public void Promotion_IsSpreadEvenlyOverTheCampaignDays()
    {
        var daily = ProfitEngine.SpreadDaily(1_000, 3);

        daily.Length.ShouldBe(3);
        daily.Sum().ShouldBe(1_000);
        (daily.Max() - daily.Min()).ShouldBeLessThanOrEqualTo(0.01m);
    }

    [Fact]
    public void Statement_ChannelCosts_ReduceContribution()
    {
        var s = ProfitStatement.From(
        [
            (ProfitComponent.GrossSales, 150_000m), (ProfitComponent.TradeDiscount, -10_500m), (ProfitComponent.Cogs, -125_000m),
            (ProfitComponent.Incentive, -1_395m), (ProfitComponent.Transport, -1_500m), (ProfitComponent.Promotion, -2_000m), (ProfitComponent.CreditCost, -3_096m),
        ]);

        s.NetSales.ShouldBe(139_500);
        s.GrossProfit.ShouldBe(14_500);
        s.Contribution.ShouldBe(6_509);
        s.NetProfit.ShouldBe(6_509);
        s.CostToServe.ShouldBe(7_991);
        ProfitComponents.LossReasons(s with { NetProfit = -1 }).ShouldContain("خصم تجاري 7%");
    }

    [Fact]
    public void ParameterSet_UsesVersionValue_AndFallsBackToDefault()
    {
        var version = Guid.NewGuid();
        var set = new ParameterSet(new Dictionary<string, (Guid, decimal)> { [CostKeys.FuelPrice] = (version, 1_300) });

        set[CostKeys.FuelPrice].ShouldBe(1_300);
        set[CostKeys.WorkDays].ShouldBe(26);
        set.Ref(CostKeys.FuelPrice, CostKeys.WorkDays).ShouldBe($"{version.ToString("N")[..8]},default");
    }

    [Fact]
    public void CostParameter_Validates_AndVersionsDoNotOverlap()
    {
        CostParameter.Create(Guid.NewGuid(), "unknown.key", 1, new DateOnly(2026, 1, 1), "المالي", null).Error.ShouldBe(ProfitabilityErrors.UnknownParameter);
        CostParameter.Create(Guid.NewGuid(), CostKeys.FuelPrice, -1, new DateOnly(2026, 1, 1), "المالي", null).Error.ShouldBe(ProfitabilityErrors.InvalidValue);

        var old = CostParameter.Create(Guid.NewGuid(), CostKeys.FuelPrice, 1_100, new DateOnly(2026, 1, 1), "المالي", null).Value;
        old.CloseBefore(new DateOnly(2026, 9, 10)); // BR-14: نسخة جديدة تبدأ في 10/9
        old.CoversDate(new DateOnly(2026, 9, 9)).ShouldBeTrue();
        old.CoversDate(new DateOnly(2026, 9, 10)).ShouldBeFalse();
    }
}
