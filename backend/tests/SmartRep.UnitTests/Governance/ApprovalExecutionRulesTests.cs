using SmartRep.Governance.Domain.Approvals;

namespace SmartRep.UnitTests.Governance;

/// <summary>
/// F2.2 (الحالة 3.8.3): القرار النهائي يرفع حدثه ويترك التنفيذ «قيد التنفيذ»، ثم تُسجَّل نتيجته مرة واحدة:
/// «منفّذ» أو «تعذّر التنفيذ» بسببه. والطلب الذي لم يُحسم أو أُلغي لا تنفيذ له.
/// </summary>
public sealed class ApprovalExecutionRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 4, 8, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Window = TimeSpan.FromHours(24);
    private static readonly Guid Rep = Guid.NewGuid();
    private static readonly Approver Supervisor = new(Guid.NewGuid(), "المشرف", ApprovalLevels.Supervisor);

    private static ApprovalRequest Request(decimal amount = 100_000) => ApprovalRequest.Submit(
        Guid.NewGuid(), "SalesInvoice", Guid.NewGuid(), "فاتورة", null, "خصم", amount, amount, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Rep, "المندوب",
        ApprovalLevels.ForAmount(amount, 500_000, 2_000_000), 1, Now, Window);

    [Theory]
    [InlineData(Decision.Approve, null, ApprovalStatus.Approved)]
    [InlineData(Decision.Reject, "خصم مبالغ فيه", ApprovalStatus.Rejected)]
    [InlineData(Decision.Return, "عدّل الكمية", ApprovalStatus.Returned)]
    public void FinalDecision_RaisesItsEvent_AndAwaitsExecution(Decision decision, string? note, ApprovalStatus status)
    {
        var request = Request();

        request.Decide(Supervisor, decision, note, Now, Window).Value.ShouldBeTrue();

        request.Status.ShouldBe(status);
        request.Execution.ShouldBe(ApprovalExecution.Pending);
        var decided = request.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<ApprovalDecidedEvent>();
        decided.ShouldBe(new ApprovalDecidedEvent(request.Id, "SalesInvoice", request.SourceId, decision, Supervisor.Id, Supervisor.Name, note)
        {
            EventId = decided.EventId,
            OccurredOnUtc = decided.OccurredOnUtc,
        });
    }

    [Fact]
    public void PartialApproval_IsNotFinal_SoNothingToExecute()
    {
        var request = Request(1_500_000);

        request.Decide(Supervisor, Decision.Approve, null, Now, Window).Value.ShouldBeFalse();

        request.Execution.ShouldBe(ApprovalExecution.None);
        request.DomainEvents.ShouldBeEmpty();
        request.RecordExecution(null, Now).ShouldBeFalse();
    }

    [Fact]
    public void CancelledRequest_HasNoEffect()
    {
        var request = Request();

        request.Cancel(Rep, "المندوب", Now).IsSuccess.ShouldBeTrue();

        request.Execution.ShouldBe(ApprovalExecution.None);
        request.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Executed_IsRecordedOnce_WithAStep()
    {
        var request = Request();
        request.Decide(Supervisor, Decision.Approve, null, Now, Window);

        request.RecordExecution(null, Now.AddSeconds(2)).ShouldBeTrue();
        request.RecordExecution("حدث مُعاد", Now.AddSeconds(9)).ShouldBeFalse();

        request.Execution.ShouldBe(ApprovalExecution.Executed);
        request.ExecutionError.ShouldBeNull();
        request.ExecutedAtUtc.ShouldBe(Now.AddSeconds(2));
        request.Steps.Select(s => s.Action).ShouldBe([ApprovalAction.Submitted, ApprovalAction.Approved, ApprovalAction.Executed]);
    }

    [Fact]
    public void Failed_KeepsTheDecision_AndRecordsTheReason()
    {
        var request = Request();
        request.Decide(Supervisor, Decision.Approve, null, Now, Window);

        request.RecordExecution("  رصيد «ماء 1.5 لتر» في المصدر 3 فقط، والمطلوب 4.  ", Now).ShouldBeTrue();

        request.Status.ShouldBe(ApprovalStatus.Approved);
        request.DecidedByName.ShouldBe(Supervisor.Name);
        request.Execution.ShouldBe(ApprovalExecution.Failed);
        request.ExecutionError.ShouldBe("رصيد «ماء 1.5 لتر» في المصدر 3 فقط، والمطلوب 4.");
        var step = request.Steps.Last();
        step.Action.ShouldBe(ApprovalAction.ExecutionFailed);
        step.ActorId.ShouldBeNull();
        step.Note.ShouldBe(request.ExecutionError);
    }

    [Fact]
    public void LongFailureReason_IsTruncatedToTheColumn()
    {
        var request = Request();
        request.Decide(Supervisor, Decision.Approve, null, Now, Window);

        request.RecordExecution(new string('س', 900), Now);

        request.ExecutionError!.Length.ShouldBe(ApprovalRequest.MaxNoteLength);
    }
}
