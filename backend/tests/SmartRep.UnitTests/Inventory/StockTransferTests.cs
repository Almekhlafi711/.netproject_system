using SmartRep.Inventory.Domain.Documents;
using static SmartRep.UnitTests.Inventory.InventoryFixture;

namespace SmartRep.UnitTests.Inventory;

/// <summary>
/// F5.1: التحويل والاستلام كما هما اليوم (UC-16، UC-17، الحالة 3.8.2): الخروج إلى «في الطريق»، والاستلام المطابق يُغلق،
/// والنقص ينتظر اعتماد غير المرسل والمستلم (BR-02)، ولا استلام أكثر من المرسل.
/// </summary>
public sealed class StockTransferTests
{
    private static StockTransfer Loading(decimal water = 10, decimal juice = 4) => StockTransfer.Dispatch(
        "TRF-0001", TransferKind.Loading, Warehouse(), Van(), [(Water, water), (Juice, juice)], Keeper, Now, " للتحميل ", requestId: Guid.NewGuid());

    [Fact]
    public void Dispatch_IsInTransit_AndBelongsToTheVanItsRepAndTeam()
    {
        var warehouse = Warehouse();
        var van = Van();
        var transfer = StockTransfer.Dispatch("TRF-0001", TransferKind.Loading, warehouse, van, [(Water, 10m)], Keeper, Now, null, null);

        transfer.Status.ShouldBe(TransferStatus.InTransit);
        (transfer.FromLocationId, transfer.ToLocationId).ShouldBe((warehouse.Id, van.Id));
        (transfer.RepId, transfer.TeamId).ShouldBe((van.RepId, van.TeamId));
        (transfer.DispatchedById, transfer.DispatchedAtUtc).ShouldBe((Keeper.Id, Now));
        transfer.Lines.Single().Dispatched.ShouldBe(10);
        transfer.VarianceQuantity.ShouldBe(0);
    }

    [Fact]
    public void Return_FromVanToWarehouse_StillBelongsToTheVan()
    {
        var van = Van();
        var transfer = StockTransfer.Dispatch("TRF-0002", TransferKind.Return, van, Warehouse(), [(Water, 3m)], Rep, Now, null, null);
        transfer.RepId.ShouldBe(van.RepId);
    }

    [Fact]
    public void Receive_Everything_ClosesTheTransfer()
    {
        var transfer = Loading();

        transfer.Receive(new Dictionary<Guid, decimal>(), Rep, Now.AddHours(1), null, null, 0).IsSuccess.ShouldBeTrue();

        transfer.Status.ShouldBe(TransferStatus.Received);
        transfer.Lines.ShouldAllBe(l => l.Received == l.Dispatched);
        (transfer.ReceivedById, transfer.ReceivedAtUtc).ShouldBe(((Guid?)Rep.Id, (DateTime?)Now.AddHours(1)));
    }

    [Fact]
    public void Receive_Short_WaitsForVarianceApproval_WithTheMissingQuantity()
    {
        var transfer = Loading(water: 10, juice: 4);

        transfer.Receive(new Dictionary<Guid, decimal> { [Water.Id] = 7 }, Rep, Now, VarianceReason.DamagedOrLost, " كرتون تالف ", 0).IsSuccess.ShouldBeTrue();

        transfer.Status.ShouldBe(TransferStatus.PendingVariance);
        transfer.VarianceQuantity.ShouldBe(3);
        transfer.ReceiveNote.ShouldBe("كرتون تالف");
    }

    [Theory]
    [InlineData(11)]
    [InlineData(-1)]
    public void Receive_MoreThanDispatchedOrNegative_IsRejected(decimal received)
    {
        var transfer = Loading(water: 10);

        var result = transfer.Receive(new Dictionary<Guid, decimal> { [Water.Id] = received }, Rep, Now, VarianceReason.DamagedOrLost, null, 0);

        result.Error.Code.ShouldBe("Inventory.ReceiveExceedsDispatched");
        transfer.Status.ShouldBe(TransferStatus.InTransit);
    }

    [Fact]
    public void Receive_Twice_IsRejected()
    {
        var transfer = Loading();
        transfer.Receive(new Dictionary<Guid, decimal>(), Rep, Now, null, null, 0);

        transfer.Receive(new Dictionary<Guid, decimal>(), Rep, Now, null, null, 0).Error.Code.ShouldBe("Inventory.InvalidStatus");
    }

    [Fact]
    public void SettleVariance_ByTheReceiverOrTheDispatcher_IsRejected_BR02()
    {
        var transfer = Loading();
        transfer.Receive(new Dictionary<Guid, decimal> { [Water.Id] = 7 }, Rep, Now, VarianceReason.DamagedOrLost, "ناقص", 0);

        transfer.SettleVariance(Rep, Now).Error.Code.ShouldBe("BR-02.SelfApproval");
        transfer.SettleVariance(Keeper, Now).Error.Code.ShouldBe("BR-02.SelfApproval");
        transfer.Status.ShouldBe(TransferStatus.PendingVariance);
    }

    [Fact]
    public void SettleVariance_ByAnotherPerson_SettlesIt()
    {
        var transfer = Loading();
        transfer.Receive(new Dictionary<Guid, decimal> { [Water.Id] = 7 }, Rep, Now, VarianceReason.DamagedOrLost, "ناقص", 0);

        transfer.SettleVariance(Supervisor, Now.AddHours(2)).IsSuccess.ShouldBeTrue();

        transfer.Status.ShouldBe(TransferStatus.Settled);
        (transfer.SettledById, transfer.SettledAtUtc).ShouldBe(((Guid?)Supervisor.Id, (DateTime?)Now.AddHours(2)));
    }

    [Fact]
    public void SettleVariance_WithoutAVariance_IsRejected()
    {
        var transfer = Loading();
        transfer.Receive(new Dictionary<Guid, decimal>(), Rep, Now, null, null, 0);

        transfer.SettleVariance(Supervisor, Now).Error.Code.ShouldBe("Inventory.InvalidStatus");
    }
}
