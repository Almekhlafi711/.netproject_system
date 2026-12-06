using SmartRep.Inventory.Domain.Stock;
using static SmartRep.UnitTests.Inventory.InventoryFixture;

namespace SmartRep.UnitTests.Inventory;

/// <summary>
/// F5.1: دفتر المخزون هو الطريق الوحيد لتغيير الرصيد (BR-09). كل حركة تحمل مستندها ورصيدها بعدها، والخروج لا يتجاوز الرصيد،
/// والرصيد في كل لحظة مجموع حركاته.
/// </summary>
public sealed class StockLedgerTests
{
    [Fact]
    public void Post_In_RaisesBalance_AndRecordsTheMovementWithItsDocument()
    {
        var warehouse = Warehouse();
        var balance = StockBalance.Empty(warehouse, Water.Id);
        var doc = Doc("Opening");

        var movement = StockLedger.Post(warehouse, balance, Water, 100, MovementType.Opening, doc, Now, Keeper.Id, Keeper.Name).Value;

        balance.Quantity.ShouldBe(100);
        balance.LastMovementId.ShouldBe(movement.Id);
        balance.UpdatedAtUtc.ShouldBe(Now);
        (movement.LocationId, movement.ProductId, movement.Quantity, movement.BalanceAfter).ShouldBe((warehouse.Id, Water.Id, 100m, 100m));
        (movement.DocumentKind, movement.DocumentId, movement.DocumentNumber).ShouldBe((doc.Kind, doc.Id, doc.Number));
        (movement.UnitCost, movement.ByUserId, movement.ByName).ShouldBe((Water.UnitCost, (Guid?)Keeper.Id, Keeper.Name));
    }

    [Fact]
    public void Post_OutBeyondTheBalance_IsRejected_AndChangesNothing()
    {
        var warehouse = Warehouse();
        var balance = StockBalance.Empty(warehouse, Water.Id);
        StockLedger.Post(warehouse, balance, Water, 5, MovementType.Opening, Doc(), Now, null, "system");

        var result = StockLedger.Post(warehouse, balance, Water, -6, MovementType.TransferOut, Doc(), Now, Keeper.Id, Keeper.Name);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Inventory.InsufficientStock");
        balance.Quantity.ShouldBe(5);
    }

    [Fact]
    public void Post_OutOfTheExactBalance_LeavesZero()
    {
        var van = Van();
        var balance = StockBalance.Empty(van, Water.Id);
        StockLedger.Post(van, balance, Water, 5, MovementType.TransferIn, Doc(), Now, null, "system");

        var movement = StockLedger.Post(van, balance, Water, -5, MovementType.Sale, Doc("Invoice"), Now, Rep.Id, Rep.Name).Value;

        (balance.Quantity, movement.BalanceAfter).ShouldBe((0m, 0m));
        (movement.RepId, movement.TeamId).ShouldBe((van.RepId, van.TeamId));
    }

    [Fact]
    public void BalanceAfterAnyMixOfMovements_EqualsTheSumOfThoseMovements()
    {
        var van = Van();
        var balance = StockBalance.Empty(van, Juice.Id);
        decimal[] quantities = [40, -12, 8, -3, -33, 25, -1];
        var movements = new List<StockMovement>();

        foreach (var q in quantities)
        {
            var type = q > 0 ? MovementType.TransferIn : MovementType.Sale;
            movements.Add(StockLedger.Post(van, balance, Juice, q, type, Doc(), Now, Rep.Id, Rep.Name).Value);
        }

        balance.Quantity.ShouldBe(movements.Sum(m => m.Quantity));
        movements[^1].BalanceAfter.ShouldBe(balance.Quantity);

        // كل حركة تحمل الرصيد بعدها: الدفتر يُقرأ كشف حساب دون إعادة حساب
        var running = 0m;
        foreach (var m in movements)
        {
            running += m.Quantity;
            m.BalanceAfter.ShouldBe(running);
        }
    }
}
