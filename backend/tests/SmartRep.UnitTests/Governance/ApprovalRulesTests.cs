using SmartRep.Field.Domain.Finance;
using SmartRep.Governance.Domain.Approvals;

namespace SmartRep.UnitTests.Governance;

/// <summary>قواعد محرك الاعتماد (FR-38، UC-21) والإغلاق اليومي (UC-19) على مستوى النطاق.</summary>
public sealed class ApprovalRulesTests
{
    private static readonly DateTime Now = new(2026, 10, 10, 8, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Window = TimeSpan.FromHours(24);
    private static readonly Guid Rep = Guid.NewGuid();

    private static ApprovalRequest Request(decimal amount, int requesterLevel = 0) => ApprovalRequest.Submit(
        Guid.NewGuid(), "Expense", Guid.NewGuid(), "مصروف", null, "سبب", amount, amount, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Rep, "المندوب",
        ApprovalLevels.ForAmount(amount, 500_000, 2_000_000), requesterLevel + 1, Now, Window);

    [Theory]
    [InlineData(400_000, 1)]
    [InlineData(1_500_000, 2)]
    [InlineData(5_000_000, 3)]
    public void RequiredLevel_FollowsAmountThresholds(decimal amount, int level) => Request(amount).RequiredLevel.ShouldBe(level);

    [Fact]
    public void Approval_ClimbsLevels_UntilRequiredLevel()
    {
        var request = Request(1_500_000);

        request.Decide(new Approver(Guid.NewGuid(), "المشرف", 1), Decision.Approve, null, Now, Window).Value.ShouldBeFalse();
        request.CurrentLevel.ShouldBe(2);
        request.Decide(new Approver(Guid.NewGuid(), "مشرف آخر", 1), Decision.Approve, null, Now, Window).Error.Code.ShouldBe("Approval.LevelTooLow");

        request.Decide(new Approver(Guid.NewGuid(), "مدير المبيعات", 2), Decision.Approve, null, Now, Window).Value.ShouldBeTrue();
        request.Status.ShouldBe(ApprovalStatus.Approved);
        request.Steps.Count.ShouldBe(3); // تقديم + اعتماد جزئي + اعتماد نهائي
    }

    [Fact]
    public void HigherLevel_CanFinalizeDirectly_AndRequesterCannotDecide()
    {
        var request = Request(100_000);

        request.Decide(new Approver(Rep, "المندوب", 3), Decision.Approve, null, Now, Window).Error.Code.ShouldBe("BR-02.SelfApproval");
        request.Decide(new Approver(Guid.NewGuid(), "المدير العام", 3), Decision.Approve, null, Now, Window).Value.ShouldBeTrue();
    }

    [Fact]
    public void SupervisorRequest_StartsAboveTheirOwnLevel()
    {
        var request = Request(100_000, requesterLevel: 1);

        request.CurrentLevel.ShouldBe(2);
        request.RequiredLevel.ShouldBe(2);
    }

    [Fact]
    public void RejectOrReturn_RequiresNote()
    {
        var request = Request(100_000);
        request.Decide(new Approver(Guid.NewGuid(), "المشرف", 1), Decision.Reject, " ", Now, Window).Error.Code.ShouldBe("Approval.NoteRequired");
        request.Decide(new Approver(Guid.NewGuid(), "المشرف", 1), Decision.Return, "أعد العد", Now, Window).Value.ShouldBeTrue();
        request.Status.ShouldBe(ApprovalStatus.Returned);
    }

    [Fact]
    public void Overdue_EscalatesToNextLevel()
    {
        var request = Request(100_000);

        request.EscalateIfOverdue(Now.AddHours(1), Window).ShouldBeFalse();
        request.EscalateIfOverdue(Now.AddHours(25), Window).ShouldBeTrue();

        request.CurrentLevel.ShouldBe(2);
        request.RequiredLevel.ShouldBe(2);
        request.EscalationCount.ShouldBe(1);
        request.Steps.Last().Action.ShouldBe(ApprovalAction.Escalated);
    }

    [Fact]
    public void Closing_ExpectedCashAndReimbursement()
    {
        var withCash = new DaySummary(6, 6, 18, 4, 500_000, 300_000, 200_000, 320_000, 0, 0, 60_000, 20_000);
        withCash.ExpectedCash.ShouldBe(300_000);
        withCash.Reimbursement.ShouldBe(0);

        var expensesOnly = new DaySummary(3, 6, 10, 0, 0, 0, 0, 0, 0, 0, 0, 55_000);
        expensesOnly.ExpectedCash.ShouldBe(0);
        expensesOnly.Reimbursement.ShouldBe(55_000);
    }
}
