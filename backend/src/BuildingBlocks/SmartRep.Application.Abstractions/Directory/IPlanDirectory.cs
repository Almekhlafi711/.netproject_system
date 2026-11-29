namespace SmartRep.Application.Abstractions.Directory;

/// <summary>زيارة مخططة كما تحتاجها وحدة الميدان.</summary>
public sealed record PlannedStop(Guid PlanId, Guid CustomerId, string CustomerName, int Sequence, TimeOnly? PlannedTime, decimal? Latitude, decimal? Longitude);

/// <summary>سطر مزيج هدف: فئة بالقيمة والكمية.</summary>
public sealed record DirectoryTargetLine(string Category, decimal Amount, decimal Quantity);

/// <summary>هدف مندوب شهري بمزيجه (FR-08) كما تحتاجه الربحية لكشف تحايل الأهداف (FR-28).</summary>
public sealed record DirectoryTarget(
    Guid Id, Guid RepId, string RepName, Guid? TeamId, DateOnly Month, decimal AmountTarget, decimal QuantityTarget, bool Approved,
    IReadOnlyList<DirectoryTargetLine> Lines);

/// <summary>
/// دليل خطط السير والأهداف: عقد بين الوحدات. وحدة الميدان تقارن الزيارات الفعلية بالخطة المنشورة
/// (الالتزام بالخطة FR-22، والتأخر والانحراف FR-20)، والربحية تقارن المبيعات الفعلية بمزيج الهدف (FR-28)،
/// دون قراءة جداول planning. تنفّذه وحدة التخطيط.
/// </summary>
public interface IPlanDirectory
{
    /// <summary>زيارات يوم المندوب من خطته المنشورة، مرتبة.</summary>
    Task<IReadOnlyList<PlannedStop>> GetDayStopsAsync(Guid repId, DateOnly date, CancellationToken cancellationToken);

    /// <summary>زيارات يوم لعدة مناديب دفعة واحدة (للوحة الفريق).</summary>
    Task<IReadOnlyList<(Guid RepId, PlannedStop Stop)>> GetDayStopsAsync(IReadOnlyCollection<Guid> repIds, DateOnly date, CancellationToken cancellationToken);

    /// <summary>أهداف شهر بمزيجها، في نطاق المستخدم الحالي.</summary>
    Task<IReadOnlyList<DirectoryTarget>> GetTargetsAsync(DateOnly month, CancellationToken cancellationToken);

    /// <summary>الأشهر التي لها أهداف في نطاق المستخدم، الأحدث أولاً.</summary>
    Task<IReadOnlyList<DateOnly>> GetTargetMonthsAsync(CancellationToken cancellationToken);
}
