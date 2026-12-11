using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using static SmartRep.UnitTests.Inventory.InventoryFixture;

namespace SmartRep.UnitTests.Inventory;

/// <summary>
/// F5.5 (UC-16 «فرق عند الاستلام»، النشاط 3.6.8، الحالة 3.8.2، BR-09، D5.4، D5.7): فرق الاستلام سببه إلزامي، ويحدد السبب
/// المسؤول (المرسل لنقص الصرف، والمستلم لتلف أو فقد)؛ ما كان ضمن حد التسامح يُسوّى آلياً، وما تجاوزه ينتظر الاعتماد، والرفض
/// يعيده للعدّ. والتسوية حركة مستقلة على موقع «فروق التحويل» باسم المسؤول، فالخارج = المستلم + الفرق، ولا كمية بلا مالك.
/// </summary>
public sealed class TransferVarianceTests
{
    private static StockTransfer Loading(decimal water = 10) => StockTransfer.Dispatch(
        "LOD-0001", TransferKind.Loading, Warehouse(), Van(), [(Water, water), (Juice, 4m)], Keeper, Now, null, requestId: Guid.NewGuid());

    private static Dictionary<Guid, decimal> Short(decimal water) => new() { [Water.Id] = water };

    [Fact]
    public void ShortReceipt_WithoutAReason_IsRejected_AndNothingIsReceived()
    {
        var transfer = Loading();

        var result = transfer.Receive(Short(7), Rep, Now, reason: null, note: "ناقص", tolerancePercent: 0);

        result.Error.Code.ShouldBe("Inventory.VarianceReasonRequired");
        transfer.Status.ShouldBe(TransferStatus.InTransit);
        transfer.Lines.ShouldAllBe(l => l.Received == null);
    }

    [Theory]
    [InlineData(VarianceReason.ShortDispatched, true)]
    [InlineData(VarianceReason.DamagedOrLost, false)]
    public void TheReason_NamesWhoIsResponsible(VarianceReason reason, bool dispatcher)
    {
        var transfer = Loading();

        var entered = transfer.Receive(Short(7), Rep, Now, reason, null, tolerancePercent: 0).Value;

        transfer.Status.ShouldBe(TransferStatus.PendingVariance);
        transfer.VarianceReason.ShouldBe(reason);
        (transfer.ResponsibleId, transfer.ResponsibleName).ShouldBe(dispatcher ? (Keeper.Id, Keeper.Name) : (Rep.Id, Rep.Name));
        entered.ShouldBe([(Water, 7m), (Juice, 4m)]);
        transfer.VarianceLines.ShouldBe([(Water, 3m)]);
    }

    [Fact]
    public void VarianceWithinTolerance_SettlesAutomatically()
    {
        var transfer = Loading(water: 10); // أُرسل 14، ونقص 1 = 7.1%

        transfer.Receive(Short(9), Rep, Now, VarianceReason.DamagedOrLost, null, tolerancePercent: 10).IsSuccess.ShouldBeTrue();

        transfer.Status.ShouldBe(TransferStatus.Settled);
        transfer.SettledAtUtc.ShouldBe(Now);
        transfer.VarianceLines.ShouldBe([(Water, 1m)]);
    }

    [Fact]
    public void VarianceAboveTolerance_OrAnyVarianceAtZeroTolerance_WaitsForApproval()
    {
        var above = Loading(water: 10);
        above.Receive(Short(8), Rep, Now, VarianceReason.DamagedOrLost, null, tolerancePercent: 10);
        above.Status.ShouldBe(TransferStatus.PendingVariance);

        var zero = Loading(water: 10);
        zero.Receive(Short(9.99m), Rep, Now, VarianceReason.DamagedOrLost, null, tolerancePercent: 0);
        zero.Status.ShouldBe(TransferStatus.PendingVariance);
    }

    [Fact]
    public void Rejection_SendsItBackForRecount_AndTheRecountAddsOnlyWhatWasFound()
    {
        var transfer = Loading(water: 10);
        transfer.Receive(Short(7), Rep, Now, VarianceReason.DamagedOrLost, null, 0);

        transfer.SendBackForRecount(Supervisor, "أعد العدّ", Now).IsSuccess.ShouldBeTrue();
        transfer.Status.ShouldBe(TransferStatus.Recount);
        (transfer.VarianceReason, transfer.ResponsibleId).ShouldBe((null, null));

        // لا يقل العدّ الثاني عما دخل السيارة بالأول: ما دخل لا يخرج إلا بحركة
        transfer.Receive(Short(6), Rep, Now, VarianceReason.DamagedOrLost, null, 0).Error.Code.ShouldBe("Inventory.RecountBelowReceived");

        var entered = transfer.Receive(Short(10), Rep, Now.AddHours(1), reason: null, note: null, tolerancePercent: 0).Value;
        entered.ShouldBe([(Water, 3m)]);
        transfer.Status.ShouldBe(TransferStatus.Received);
    }

    [Fact]
    public void Recount_IsOnlyForAVarianceAwaitingApproval()
    {
        var transfer = Loading();
        transfer.SendBackForRecount(Supervisor, null, Now).Error.Code.ShouldBe("Inventory.InvalidStatus");
    }

    [Fact]
    public void TheVarianceMovement_SitsOnTheBranchVarianceLocation_InTheResponsiblesName()
    {
        var variance = StockLocation.TransferVariance(CompanyId, BranchId);
        var balance = StockBalance.Empty(variance, Water.Id);

        var movement = StockLedger.Post(variance, balance, Water, 3, MovementType.Variance, Doc(), Now, Supervisor.Id, Supervisor.Name, Rep.Id, Rep.Name).Value;

        (variance.Kind, variance.BranchId, variance.RepId).ShouldBe((LocationKind.Variance, BranchId, (Guid?)null));
        (movement.Quantity, movement.Type, movement.ResponsibleId, movement.ResponsibleName).ShouldBe((3m, MovementType.Variance, (Guid?)Rep.Id, Rep.Name));
        balance.Quantity.ShouldBe(3);
    }
}
