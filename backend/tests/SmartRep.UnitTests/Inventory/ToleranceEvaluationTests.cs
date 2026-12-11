using SmartRep.Inventory.Domain.Variances;

namespace SmartRep.UnitTests.Inventory;

/// <summary>
/// تقييم التسامح في الاستلام (D5.4 المعدَّل، القراران 3 و4): المستند كله أو لا شيء، والحدود صفر افتراضاً، ولكل شرط مانع سببه.
/// </summary>
public sealed class ToleranceEvaluationTests
{
    private static readonly DateTime Modified = new(2026, 12, 11, 7, 0, 0, DateTimeKind.Utc);
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid();

    private static TolerancePolicy Policy(decimal percent, decimal line, decimal document, decimal daily) => new(
        new PolicyValue("inventory.receipt.tolerance_percent", percent, Modified),
        new PolicyValue("inventory.receipt.tolerance_max_value", line, Modified),
        new PolicyValue("inventory.receipt.tolerance_document_max_value", document, Modified),
        new PolicyValue("inventory.receipt.tolerance_daily_max_value", daily, null));

    private static readonly TolerancePolicy Open = Policy(10, 5_000, 10_000, 20_000);

    private static ToleranceLine Line(Guid id, decimal dispatched, decimal reported, VarianceReason? reason, decimal cost = 1_000) =>
        new(id, "صنف", dispatched, reported, reason, cost);

    [Fact]
    public void DefaultZeroPolicies_NeverAutoSettle()
    {
        var evaluation = ToleranceEvaluation.Evaluate(Policy(0, 0, 0, 0), [Line(A, 100, 99, VarianceReason.Damaged)], disputed: false);

        evaluation.NeedsDailyCheck.ShouldBeFalse();
        evaluation.WithDaily(0).Eligible.ShouldBeFalse();
        evaluation.Blockers.ShouldContain(ToleranceBlocker.LinePercent);
        evaluation.Blockers.ShouldContain(ToleranceBlocker.LineValue);
        evaluation.Blockers.ShouldContain(ToleranceBlocker.DocumentValue);
    }

    [Fact]
    public void WithinEveryLimit_IsEligible_AfterTheDailyCheck()
    {
        var evaluation = ToleranceEvaluation.Evaluate(Open, [Line(A, 100, 98, VarianceReason.Damaged), Line(B, 50, 49, VarianceReason.Lost)], disputed: false);

        evaluation.NeedsDailyCheck.ShouldBeTrue();
        evaluation.DocumentValue.ShouldBe(3_000);
        var final = evaluation.WithDaily(10_000);
        final.Eligible.ShouldBeTrue();
        final.DailyUsedBefore.ShouldBe(10_000);
        final.Blockers.ShouldBeEmpty();
    }

    [Fact]
    public void TheDailyCap_BlocksWhatTheDocumentCapAllows()
    {
        var evaluation = ToleranceEvaluation.Evaluate(Open, [Line(A, 100, 98, VarianceReason.Damaged)], disputed: false).WithDaily(18_500);

        evaluation.Eligible.ShouldBeFalse();
        evaluation.Blockers.ShouldBe([ToleranceBlocker.DailyValue]);
    }

    [Theory]
    [InlineData(VarianceReason.ShortDispatched, ToleranceBlocker.ReasonNotEligible)]
    public void AShortDispatchClaim_IsNeverAutoSettled(VarianceReason reason, ToleranceBlocker blocker)
    {
        var evaluation = ToleranceEvaluation.Evaluate(Open, [Line(A, 100, 99, reason)], disputed: false);

        evaluation.NeedsDailyCheck.ShouldBeFalse();
        evaluation.Blockers.ShouldBe([blocker]);
    }

    [Fact]
    public void AnyOverage_BlocksTheWholeDocument_AndIsNotNettedAgainstAShortage()
    {
        // نقص 2 وزيادة 2: لا مقاصة، فالقيمة 4 وحدات والزيادة تمنع
        var evaluation = ToleranceEvaluation.Evaluate(Open, [Line(A, 100, 98, VarianceReason.Damaged), Line(B, 50, 52, null)], disputed: false);

        evaluation.DocumentValue.ShouldBe(4_000);
        evaluation.Blockers.ShouldBe([ToleranceBlocker.Overage]);
        evaluation.NeedsDailyCheck.ShouldBeFalse();
    }

    [Fact]
    public void OneLineAboveTheLimit_SendsTheWholeDocumentToReview()
    {
        var evaluation = ToleranceEvaluation.Evaluate(Open, [Line(A, 100, 99, VarianceReason.Damaged), Line(B, 10, 5, VarianceReason.Lost)], disputed: false);

        evaluation.Blockers.ShouldBe([ToleranceBlocker.LinePercent]);
        evaluation.Lines.Single(l => l.ProductId == A).WithinPercent.ShouldBeTrue();
        evaluation.Lines.Single(l => l.ProductId == B).WithinPercent.ShouldBeFalse();
    }

    [Fact]
    public void UnknownCost_AndADisputedRound_AreBlockers()
    {
        ToleranceEvaluation.Evaluate(Open, [Line(A, 100, 99, VarianceReason.Damaged, cost: 0)], disputed: false).Blockers
            .ShouldBe([ToleranceBlocker.UnknownCost]);
        ToleranceEvaluation.Evaluate(Open, [Line(A, 100, 99, VarianceReason.Damaged)], disputed: true).Blockers
            .ShouldBe([ToleranceBlocker.Disputed]);
    }

    [Fact]
    public void TheLineValueCap_AppliesPerProduct()
    {
        var evaluation = ToleranceEvaluation.Evaluate(Policy(10, 1_500, 10_000, 20_000), [Line(A, 100, 98, VarianceReason.Damaged)], disputed: false);

        evaluation.Blockers.ShouldBe([ToleranceBlocker.LineValue]);
        evaluation.Policy.LineMaxValue.ModifiedAtUtc.ShouldBe(Modified);
    }
}
