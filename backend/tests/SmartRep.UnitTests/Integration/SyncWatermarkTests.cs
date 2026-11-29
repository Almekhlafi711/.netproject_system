using Shouldly;
using SmartRep.Integration.Domain.Sync;

namespace SmartRep.UnitTests.Integration;

/// <summary>
/// نقطة المزامنة: القاعدة التي إن أخطأت ضاعت سجلات من نظام الشركة بصمت أو تكررت بلا نهاية.
/// </summary>
public sealed class SyncWatermarkTests
{
    private static readonly DateTime T0 = new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Since_IsFullSync_WhenNeverSynced_AndOverlapsFiveMinutesOtherwise()
    {
        SyncWatermark.Since(null).ShouldBeNull();
        SyncWatermark.Since(T0).ShouldBe(T0.AddMinutes(-5));
    }

    [Fact]
    public void Next_AdvancesToNewestApplied()
    {
        SyncWatermark.Next(T0, T0.AddMinutes(10), null).ShouldBe(T0.AddMinutes(10));
        SyncWatermark.Next(null, T0, null).ShouldBe(T0);
    }

    [Fact]
    public void Next_StaysPut_WhenNothingArrived()
    {
        SyncWatermark.Next(T0, null, null).ShouldBe(T0);
        SyncWatermark.Next(null, null, null).ShouldBeNull();
    }

    [Fact]
    public void Next_NeverMovesBackwards_WhenOnlyOverlapRecordsArrived()
    {
        // نافذة التداخل تعيد سجلات أقدم من النقطة؛ وصولها لا يعيد النقطة إلى الوراء
        SyncWatermark.Next(T0, T0.AddMinutes(-3), null).ShouldBe(T0);
    }

    [Fact]
    public void Next_StopsJustBeforeTheOldestFailedRecord_SoItIsFetchedAgain()
    {
        var failed = T0.AddMinutes(4);
        var next = SyncWatermark.Next(T0, T0.AddMinutes(10), failed);

        next.ShouldBe(failed.AddTicks(-1));
        next!.Value.ShouldBeLessThan(failed);
    }

    [Fact]
    public void Next_KeepsCurrent_WhenTheFailedRecordIsInsideTheOverlapWindow()
    {
        // السجل الفاشل أقدم من النقطة (وصل ضمن التداخل): لا تعود النقطة، والتداخل نفسه سيعيد جلبه
        SyncWatermark.Next(T0, T0.AddMinutes(10), T0.AddMinutes(-2)).ShouldBe(T0);
    }

    [Fact]
    public void Next_OnFirstSyncWithFailure_StopsBeforeTheFailedRecord()
    {
        var failed = T0.AddMinutes(1);
        SyncWatermark.Next(null, T0.AddMinutes(9), failed).ShouldBe(failed.AddTicks(-1));
    }
}
