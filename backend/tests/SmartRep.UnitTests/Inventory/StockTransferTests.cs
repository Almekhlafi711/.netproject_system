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

        transfer.Receive(new Dictionary<Guid, decimal>(), Rep, Now.AddHours(1), null).IsSuccess.ShouldBeTrue();

        transfer.Status.ShouldBe(TransferStatus.Received);
        transfer.Lines.ShouldAllBe(l => l.Received == l.Dispatched);
        (transfer.ReceivedById, transfer.ReceivedAtUtc).ShouldBe(((Guid?)Rep.Id, (DateTime?)Now.AddHours(1)));
    }

    [Fact]
    public void Receive_Short_WaitsForVarianceApproval_WithTheMissingQuantity()
    {
        var transfer = Loading(water: 10, juice: 4);

        transfer.Receive(new Dictionary<Guid, decimal> { [Water.Id] = 7 }, Rep, Now, " كرتون تالف ").Value.ShouldBe(
            new Dictionary<Guid, decimal> { [Water.Id] = 7, [Juice.Id] = 4 });

        transfer.Status.ShouldBe(TransferStatus.PendingVariance);
        transfer.VarianceQuantity.ShouldBe(3);
        transfer.ReceiveNote.ShouldBe("كرتون تالف");
    }

    [Fact]
    public void Receive_Negative_IsRejected()
    {
        var transfer = Loading(water: 10);

        transfer.Receive(new Dictionary<Guid, decimal> { [Water.Id] = -1 }, Rep, Now, null).Error.Code.ShouldBe("Inventory.NegativeReceipt");
        transfer.Status.ShouldBe(TransferStatus.InTransit);
    }

    [Fact]
    public void Receive_MoreThanDispatched_KeepsTheFullCount_ButEntersOnlyWhatWasDispatched_D59()
    {
        var transfer = Loading(water: 10);

        // السطر غير المذكور يُعدّ مستلماً كما صُرف، فلا يعنينا هنا إلا الماء
        transfer.Receive(new Dictionary<Guid, decimal> { [Water.Id] = 11 }, Rep, Now, null).Value[Water.Id].ShouldBe(10);

        transfer.Status.ShouldBe(TransferStatus.PendingVariance);
        transfer.Lines.Single(l => l.ProductId == Water.Id).Received.ShouldBe(11);
    }

    [Fact]
    public void Receive_Twice_IsRejected()
    {
        var transfer = Loading();
        transfer.Receive(new Dictionary<Guid, decimal>(), Rep, Now, null);

        transfer.Receive(new Dictionary<Guid, decimal>(), Rep, Now, null).Error.Code.ShouldBe("Inventory.InvalidStatus");
    }

    [Fact]
    public void Settle_ClosesAPendingVarianceOnly()
    {
        var matched = Loading();
        matched.Receive(new Dictionary<Guid, decimal>(), Rep, Now, null);
        matched.Settle("مدير المبيعات", Now).Error.Code.ShouldBe("Inventory.InvalidStatus");

        var transfer = Loading();
        transfer.Receive(new Dictionary<Guid, decimal> { [Water.Id] = 7 }, Rep, Now, null);
        transfer.Settle("مدير المبيعات", Now.AddHours(2)).IsSuccess.ShouldBeTrue();

        transfer.Status.ShouldBe(TransferStatus.Settled);
        (transfer.SettledByName, transfer.SettledAtUtc).ShouldBe(("مدير المبيعات", (DateTime?)Now.AddHours(2)));
    }
}
