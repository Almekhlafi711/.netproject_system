using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.Inventory.Domain.Variances;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.UnitTests.Inventory;

/// <summary>
/// حالة فرق الاستلام (F5.5): النطاق التحويل الحالي وحده، والسماع قبل الاعتماد، والحقول المنفصلة للمكان والحالة والمسؤولية.
/// </summary>
public sealed class TransferVarianceRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 11, 8, 0, 0, DateTimeKind.Utc);
    private static readonly Guid CompanyId = Guid.NewGuid(), BranchId = Guid.NewGuid();
    private static readonly Actor Keeper = new(Guid.NewGuid(), "أمين المستودع"), Rep = new(Guid.NewGuid(), "المندوب");
    private static readonly ProductRef Water = new(Guid.NewGuid(), "W1", "مياه", 1_000), Juice = new(Guid.NewGuid(), "J1", "عصير", 500);

    private static StockTransfer Load(params (ProductRef Product, decimal Quantity)[] lines)
    {
        var warehouse = StockLocation.Warehouse(CompanyId, BranchId, "WH", "المستودع");
        var van = StockLocation.Van(CompanyId, BranchId, "VAN", "سيارة", Rep.Id, Rep.Name, Guid.NewGuid(), null);
        return StockTransfer.Dispatch("TRF-1", TransferKind.Loading, warehouse, van, lines, Keeper, Now, null, null);
    }

    private static Dictionary<Guid, decimal> Reported(params (ProductRef Product, decimal Quantity)[] lines) => lines.ToDictionary(l => l.Product.Id, l => l.Quantity);

    [Fact]
    public void Receipt_EntersTheMatchedQuantityOnce_AndComparesWithThisTransferOnly()
    {
        var transfer = Load((Water, 10), (Juice, 10));

        var entered = transfer.Receive(Reported((Water, 8), (Juice, 12)), Rep, Now, null).Value;

        entered.ShouldBe(new Dictionary<Guid, decimal> { [Water.Id] = 8, [Juice.Id] = 10 });
        transfer.Status.ShouldBe(TransferStatus.PendingVariance);
        transfer.Round.ShouldBe(1);
        transfer.Lines.Single(l => l.ProductId == Juice.Id).Received.ShouldBe(12);
    }

    [Fact]
    public void ARecount_CannotGoBelowWhatAlreadyEntered_AndEntersOnlyTheExtra()
    {
        var transfer = Load((Water, 10));
        transfer.Receive(Reported((Water, 7)), Rep, Now, null);
        transfer.SendBackForRecount().IsSuccess.ShouldBeTrue();

        transfer.Receive(Reported((Water, 6)), Rep, Now, null).Error.ShouldBe(SmartRep.Inventory.Domain.InventoryErrors.RecountBelowEntered);
        transfer.Receive(Reported((Water, 9)), Rep, Now, null).Value.ShouldBe(new Dictionary<Guid, decimal> { [Water.Id] = 2 });
        transfer.Round.ShouldBe(2);
        transfer.Lines.Single().Entered.ShouldBe(9);
    }

    [Fact]
    public void DamagedAndLost_HearTheSender_ButLeaveResponsibilityUndetermined()
    {
        var transfer = Load((Water, 10), (Juice, 10));
        transfer.Receive(Reported((Water, 7), (Juice, 9)), Rep, Now, null);

        var variance = TransferVariance.Open(
            transfer, "TRF-1-V1", new Dictionary<Guid, VarianceReason> { [Water.Id] = VarianceReason.Damaged, [Juice.Id] = VarianceReason.Lost }, Now,
            DateOnly.FromDateTime(Now)).Value;
        variance.RequestStatement(Now, Now.AddHours(24));

        variance.Status.ShouldBe(VarianceStatus.AwaitingStatement);
        variance.StatementPartyId.ShouldBe(Keeper.Id);
        variance.FollowUp.ShouldBe(VarianceFollowUp.Sender);
        variance.ResponsibilityStatus.ShouldBe(ResponsibilityStatus.Undetermined);
        variance.FinancialLiability.ShouldBe(FinancialLiability.Undetermined);
        var damaged = variance.Lines.Single(l => l.ProductId == Water.Id);
        (damaged.Shortage, damaged.Place, damaged.Condition, damaged.ClaimedAgainst).ShouldBe((3m, GoodsPlace.Destination, GoodsCondition.Damaged, ClaimedParty.Undetermined));
        var lost = variance.Lines.Single(l => l.ProductId == Juice.Id);
        (lost.Place, lost.Condition, lost.ClaimedAgainst).ShouldBe((GoodsPlace.Unknown, GoodsCondition.Missing, ClaimedParty.Undetermined));
        variance.CustodyHolderId.ShouldBe(Rep.Id);
    }

    [Fact]
    public void AShortageWithoutAReason_IsRejected_AndAnOverageIsAlwaysOverDispatched()
    {
        var transfer = Load((Water, 10), (Juice, 10));
        transfer.Receive(Reported((Water, 7), (Juice, 11)), Rep, Now, null);

        TransferVariance.Open(transfer, "V", new Dictionary<Guid, VarianceReason>(), Now, DateOnly.FromDateTime(Now)).Error
            .ShouldBe(SmartRep.Inventory.Domain.InventoryErrors.VarianceReasonRequired);

        var variance = TransferVariance.Open(transfer, "V", new Dictionary<Guid, VarianceReason> { [Water.Id] = VarianceReason.ShortDispatched }, Now, DateOnly.FromDateTime(Now)).Value;
        var over = variance.Lines.Single(l => l.ProductId == Juice.Id);
        (over.Overage, over.Reason, over.Place, over.Condition, over.ClaimedAgainst).ShouldBe((1m, VarianceReason.OverDispatched, GoodsPlace.Destination, GoodsCondition.Sound, ClaimedParty.Sender));
        variance.Lines.Single(l => l.ProductId == Water.Id).ClaimedAgainst.ShouldBe(ClaimedParty.Sender);
        variance.DocumentValue.ShouldBe(3 * 1_000 + 1 * 500);
    }

    [Fact]
    public void OnlyTheStatementParty_Responds_Once_ThenAnIndependentApprovalIsRequested_WithBothParties()
    {
        var transfer = Load((Water, 10));
        transfer.Receive(Reported((Water, 8)), Rep, Now, null);
        var variance = TransferVariance.Open(transfer, "V", new Dictionary<Guid, VarianceReason> { [Water.Id] = VarianceReason.ShortDispatched }, Now, DateOnly.FromDateTime(Now)).Value;
        variance.RequestStatement(Now, Now.AddHours(24));

        variance.SubmitStatement(Rep, confirm: true, null, Now).Error.ShouldBe(SmartRep.Inventory.Domain.InventoryErrors.NotStatementParty);
        variance.SubmitStatement(Keeper, confirm: false, "صُرف كاملاً", Now).IsSuccess.ShouldBeTrue();
        variance.SubmitStatement(Keeper, confirm: true, null, Now).Error.ShouldBe(SmartRep.Inventory.Domain.InventoryErrors.InvalidStatus);

        variance.Status.ShouldBe(VarianceStatus.AwaitingApproval);
        variance.StatementStatus.ShouldBe(StatementStatus.Contested);
        variance.FollowUp.ShouldBe(VarianceFollowUp.Approver);
        var requested = variance.DomainEvents.OfType<ApprovalRequestedEvent>().Single();
        (requested.Type, requested.SourceId, requested.Amount, requested.RequestedById).ShouldBe((ApprovalTypes.TransferVariance, variance.Id, 2_000m, Rep.Id));
        requested.Parties!.ShouldBe(new[] { Rep.Id, Keeper.Id }, ignoreOrder: true);
    }

    [Fact]
    public void NoResponse_IsEscalated_NotConsent()
    {
        var transfer = Load((Water, 10));
        transfer.Receive(Reported((Water, 8)), Rep, Now, null);
        var variance = TransferVariance.Open(transfer, "V", new Dictionary<Guid, VarianceReason> { [Water.Id] = VarianceReason.ShortDispatched }, Now, DateOnly.FromDateTime(Now)).Value;
        variance.RequestStatement(Now, Now.AddHours(24));

        variance.ExpireStatement(Now.AddHours(23)).ShouldBeFalse();
        variance.ExpireStatement(Now.AddHours(24)).ShouldBeTrue();

        variance.StatementStatus.ShouldBe(StatementStatus.NoResponse);
        variance.Status.ShouldBe(VarianceStatus.AwaitingApproval);
        variance.ResponsibilityStatus.ShouldBe(ResponsibilityStatus.Undetermined);
        variance.DomainEvents.OfType<ApprovalRequestedEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void Settlement_AttributesEachLine_AndDeterminesResponsibility_ButNeverFinancialLiability()
    {
        var transfer = Load((Water, 10), (Juice, 10));
        transfer.Receive(Reported((Water, 8), (Juice, 11)), Rep, Now, null);
        var variance = TransferVariance.Open(transfer, "V", new Dictionary<Guid, VarianceReason> { [Water.Id] = VarianceReason.ShortDispatched }, Now, DateOnly.FromDateTime(Now)).Value;
        variance.RequestStatement(Now, Now.AddHours(24));
        variance.SubmitStatement(Keeper, confirm: true, null, Now);

        variance.MarkSettled("مدير المبيعات", "معتمد", Now).IsSuccess.ShouldBeTrue();

        variance.Status.ShouldBe(VarianceStatus.Settled);
        variance.Lines.Single(l => l.ProductId == Water.Id).Attribution.ShouldBe(LossAttribution.TransferVariance);
        variance.Lines.Single(l => l.ProductId == Juice.Id).Attribution.ShouldBe(LossAttribution.SourceToDestination);
        variance.ResponsibilityStatus.ShouldBe(ResponsibilityStatus.Determined);
        variance.FinancialLiability.ShouldBe(FinancialLiability.Undetermined);
        variance.MarkSettled("مدير المبيعات", null, Now).Error.ShouldBe(SmartRep.Inventory.Domain.InventoryErrors.InvalidStatus);
    }

    [Fact]
    public void AContestedOverage_IsRecognisedAtTheDestination_AsUnknownSource()
    {
        var transfer = Load((Water, 10));
        transfer.Receive(Reported((Water, 12)), Rep, Now, null);
        var variance = TransferVariance.Open(transfer, "V", new Dictionary<Guid, VarianceReason>(), Now, DateOnly.FromDateTime(Now)).Value;
        variance.RequestStatement(Now, Now.AddHours(24));
        variance.SubmitStatement(Keeper, confirm: false, "لم أصرف زيادة", Now);

        variance.Lines.Single().UnknownSource.ShouldBeTrue();
        variance.MarkSettled("مدير المبيعات", null, Now);
        variance.Lines.Single().Attribution.ShouldBe(LossAttribution.Destination);
    }

    [Fact]
    public void RejectionSendsTheTransferBackForRecount_AndFailureKeepsTheCaseOpen()
    {
        var transfer = Load((Water, 10));
        transfer.Receive(Reported((Water, 8)), Rep, Now, null);
        var variance = TransferVariance.Open(transfer, "V", new Dictionary<Guid, VarianceReason> { [Water.Id] = VarianceReason.Lost }, Now, DateOnly.FromDateTime(Now)).Value;
        variance.RequestStatement(Now, Now.AddHours(24));
        variance.SubmitStatement(Keeper, confirm: true, null, Now);

        variance.MarkSettlementFailed("مدير المبيعات", null, "رصيد غير كافٍ", Now).IsSuccess.ShouldBeTrue();
        variance.Status.ShouldBe(VarianceStatus.SettlementFailed);
        variance.FollowUp.ShouldBe(VarianceFollowUp.Approver);
        variance.MarkSettled("مدير المبيعات", null, Now).IsSuccess.ShouldBeTrue();

        var second = Load((Water, 10));
        second.Receive(Reported((Water, 8)), Rep, Now, null);
        var rejected = TransferVariance.Open(second, "V2", new Dictionary<Guid, VarianceReason> { [Water.Id] = VarianceReason.Lost }, Now, DateOnly.FromDateTime(Now)).Value;
        rejected.RequestStatement(Now, Now.AddHours(24));
        rejected.SubmitStatement(Keeper, confirm: true, null, Now);
        rejected.SendToRecount("مدير المبيعات", "أعد العد", Now).IsSuccess.ShouldBeTrue();
        second.SendBackForRecount().IsSuccess.ShouldBeTrue();
        (rejected.Status, rejected.FollowUp, second.Status).ShouldBe((VarianceStatus.SentToRecount, VarianceFollowUp.Receiver, TransferStatus.Recount));
    }
}
