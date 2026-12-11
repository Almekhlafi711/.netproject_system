using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Application.Approvals;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.UnitTests.Governance;

/// <summary>
/// أطراف الواقعة لا يعتمدونها (D5.8، BR-02): لا المنشئ وحده، بل كل من سمّاه المستند طرفاً (المرسل والمستلم في فرق الاستلام).
/// وإن لم يوجد معتمد مستقل في مستوى بدأ الطلب من أعلى منه، وإن لم يوجد أحد بقي معلّقاً في الإدارة العليا.
/// </summary>
public sealed class ApprovalPartiesRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 11, 8, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Window = TimeSpan.FromHours(24);
    private static readonly Guid Receiver = Guid.NewGuid(), Sender = Guid.NewGuid();

    private static ApprovalRequest Request(params Guid[] parties) => ApprovalRequest.Submit(
        Guid.NewGuid(), ApprovalTypes.TransferVariance, Guid.NewGuid(), "فرق استلام", "TRF-1", "نقص 3", 3_000, 30_000, Guid.NewGuid(), Guid.NewGuid(),
        null, Receiver, "المستلم", ApprovalLevels.Supervisor, ApprovalLevels.Supervisor, Now, Window, parties);

    [Fact]
    public void AParty_CannotDecide_AtAnyLevel_ButAnIndependentApproverCan()
    {
        var request = Request(Receiver, Sender);

        request.IsParty(Sender).ShouldBeTrue();
        request.IsParty(Receiver).ShouldBeTrue();
        request.Decide(new Approver(Sender, "المرسل", ApprovalLevels.Executive), Decision.Approve, null, Now, Window).Error.Code.ShouldBe("BR-02.PartyApproval");
        request.Decide(new Approver(Receiver, "المستلم", ApprovalLevels.Executive), Decision.Approve, null, Now, Window).Error.Code.ShouldBe("BR-02.SelfApproval");
        request.Status.ShouldBe(ApprovalStatus.Pending);

        request.Decide(new Approver(Guid.NewGuid(), "مدير المبيعات", ApprovalLevels.SalesManager), Decision.Approve, null, Now, Window).Value.ShouldBeTrue();
        request.Status.ShouldBe(ApprovalStatus.Approved);
    }

    [Fact]
    public void TheRequester_IsAlwaysAParty_EvenWhenNotListed()
    {
        var request = Request();

        request.IsParty(Receiver).ShouldBeTrue();
        request.IsParty(Sender).ShouldBeFalse();
    }

    [Fact]
    public void NoIndependentApprover_AtTheStartLevel_MovesTheRequestUp_WithAVisibleStep()
    {
        var request = Request(Sender);

        request.StartAtIndependentLevel(ApprovalLevels.SalesManager, "لا معتمد مستقل في مستوى المشرف", Now).ShouldBeTrue();

        request.CurrentLevel.ShouldBe(ApprovalLevels.SalesManager);
        request.RequiredLevel.ShouldBe(ApprovalLevels.SalesManager);
        request.Status.ShouldBe(ApprovalStatus.Pending);
        var step = request.Steps.Last();
        (step.Action, step.Level, step.Note).ShouldBe((ApprovalAction.Escalated, ApprovalLevels.SalesManager, "لا معتمد مستقل في مستوى المشرف"));
        request.StartAtIndependentLevel(ApprovalLevels.Supervisor, "لا ينزل", Now).ShouldBeFalse();
    }

    [Fact]
    public void TransferVariance_IsDecidedOnlyWithTheVarianceApprovalPermission()
    {
        ApprovalAuthority.DecisionPermission(ApprovalTypes.TransferVariance).ShouldBe(Permissions.Inventory.VarianceApprove);
        ApprovalAuthority.Permitted(p => p == Permissions.Governance.ApprovalsDecide, ApprovalTypes.TransferVariance).ShouldBeFalse();
        ApprovalAuthority.Permitted(p => p is Permissions.Governance.ApprovalsDecide or Permissions.Inventory.VarianceApprove, ApprovalTypes.TransferVariance)
            .ShouldBeTrue();
    }

    [Fact]
    public void VarianceApproval_BelongsToSalesManagerAndGeneralManager_NotToSupervisorOrTheParties()
    {
        var holders = Permissions.DefaultRolePermissions.Where(r => r.Value.Contains(Permissions.Inventory.VarianceApprove)).Select(r => r.Key).Order();
        holders.ShouldBe(new[] { Roles.GeneralManager, Roles.SalesManager }.Order());

        // من يستلم أو يصرف لا يُمنح اعتماد الفروق ولو بصلاحية إضافية (FR-35)
        Permissions.ConflictingPairs.ShouldContain((Permissions.Inventory.ReceiptConfirm, Permissions.Inventory.VarianceApprove));
        Permissions.ConflictingPairs.ShouldContain((Permissions.Inventory.TransferExecute, Permissions.Inventory.VarianceApprove));
        Permissions.ConflictingPairs.ShouldContain((Permissions.Inventory.LoadingExecute, Permissions.Inventory.VarianceApprove));
    }
}
