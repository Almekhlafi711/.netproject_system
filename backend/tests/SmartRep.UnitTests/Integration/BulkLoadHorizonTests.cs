using Shouldly;
using SmartRep.Integration.Domain.Sync;

namespace SmartRep.UnitTests.Integration;

/// <summary>
/// F3.14: حد التحميل الأول لكل مسار. ما كان عند الشركة قبل أن تصل إليه المنصة لا يصير «جديداً» لأنه وصل في تشغيل لاحق
/// (رُفض أول مرة ثم صُحح) ولا لأن المسار أُعيدت مزامنته من البداية.
/// </summary>
public sealed class BulkLoadHorizonTests
{
    private static readonly DateTime T0 = new(2026, 12, 5, 8, 0, 0, DateTimeKind.Utc);

    private static SyncState NewState() => SyncState.Create(Guid.NewGuid(), "crm.customers", "crm");

    [Fact]
    public void BeforeTheFirstRunCompletes_EveryRecordIsFromTheBulkLoad_EvenAfterAFailedRun()
    {
        var state = NewState();
        state.BulkLoadThrough.ShouldBe(DateTime.MaxValue);

        state.RecordStarted(Guid.NewGuid(), T0);
        state.RecordFailed("الـ ERP متعطل");
        state.BulkLoadThrough.ShouldBe(DateTime.MaxValue);
    }

    [Fact]
    public void TheFirstCompletedRun_SetsTheHorizon_AndNoLaterRunOrResetMovesIt()
    {
        var state = NewState();
        var newest = T0.AddDays(-1);
        state.RecordCompleted(newest, newest, withErrors: true, T0);
        state.BulkLoadThrough.ShouldBe(newest);

        state.RecordCompleted(T0.AddHours(1), T0.AddHours(1), withErrors: false, T0.AddHours(2));
        state.ResetWatermark();
        state.RecordCompleted(T0.AddHours(3), T0.AddHours(3), withErrors: false, T0.AddHours(4));
        state.BulkLoadThrough.ShouldBe(newest);
    }

    [Fact]
    public void AFirstRunThatBroughtNothing_LeavesNoBulkLoad()
    {
        var state = NewState();
        state.RecordCompleted(null, null, withErrors: false, T0);
        state.BulkLoadThrough.ShouldBeNull();
    }
}
