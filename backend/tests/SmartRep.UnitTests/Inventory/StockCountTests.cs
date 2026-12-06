using SmartRep.Inventory.Domain.Documents;
using static SmartRep.UnitTests.Inventory.InventoryFixture;

namespace SmartRep.UnitTests.Inventory;

/// <summary>F5.1: الجرد يلتقط رصيد النظام في الخادم، ولا يعتمده العادّ ولا صاحب العهدة (BR-02)، والرفض بسبب.</summary>
public sealed class StockCountTests
{
    private static StockCount Count(Actor by) => StockCount.Submit("CNT-0001", Van(), [(Water, 10m, 8m), (Juice, 4m, 4m)], by, Now, null);

    [Fact]
    public void Submit_KeepsTheSystemQuantity_AndTheDifference()
    {
        var count = Count(Rep);
        count.Lines.Select(l => l.Difference).ShouldBe([-2m, 0m]);
        count.Status.ShouldBe(CountStatus.Submitted);
    }

    [Fact]
    public void Review_ByTheCounterOrTheVanRep_IsRejected_BR02()
    {
        Count(Keeper).Review(true, Keeper, null, Now).Error.Code.ShouldBe("BR-02.SelfApproval");
        Count(Keeper).Review(true, Rep, null, Now).Error.Code.ShouldBe("BR-02.SelfApproval");
    }

    [Fact]
    public void Reject_NeedsAReason()
    {
        var count = Count(Rep);
        count.Review(false, Supervisor, " ", Now).Error.Code.ShouldBe("Inventory.ReasonRequired");
        count.Review(false, Supervisor, "أعد العدّ", Now).IsSuccess.ShouldBeTrue();
        count.Status.ShouldBe(CountStatus.Rejected);
    }
}
