using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Planning.Domain.RoutePlans;

public enum PlanPeriod
{
    Daily = 0,
    Weekly = 1,
    Monthly = 2,
}

/// <summary>
/// دورة حياة خطة السير (القسم 3.6.2): مسودة ← بانتظار الاعتماد (إن اشترطت السياسة) ← منشورة للمندوب،
/// أو معادة للتعديل بسبب.
/// </summary>
public enum PlanStatus
{
    Draft = 0,
    PendingApproval = 1,
    Published = 2,
    Returned = 3,
}

/// <summary>الغرض من الزيارة: يساعد المندوب ويُقاس به أداء الزيارة لاحقاً (S3).</summary>
public enum VisitPurpose
{
    Sales = 0,
    Collection = 1,
    Survey = 2,
    Merchandising = 3,
}

/// <summary>زيارة مخططة مع لقطة من بيانات العميل (الاسم والموقع) لحظة التخطيط.</summary>
public sealed record StopInput(
    DateOnly Date, int Sequence, Guid CustomerId, string CustomerCode, string CustomerName,
    VisitPurpose Purpose, TimeOnly? PlannedTime, string? Notes, decimal? Latitude, decimal? Longitude);

public sealed record Person(Guid Id, string Name);

/// <summary>
/// خطة السير (FR-06): زيارات المندوب لفترة (يوم/أسبوع/شهر) بترتيب كل يوم.
/// يُعدّها المشرف، ويعتمدها مدير المبيعات إن اشترطت السياسة، ثم تُنشر فتظهر للمندوب في تطبيقه.
/// </summary>
public sealed class RoutePlan : AuditableAggregateRoot
{
    private readonly List<RoutePlanStop> _stops = [];

    private RoutePlan(Guid id)
        : base(id)
    {
    }

    private RoutePlan()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid RepId { get; private set; }

    public string RepName { get; private set; } = null!;

    public Guid? TeamId { get; private set; }

    public string Title { get; private set; } = null!;

    /// <summary>مدة الخطة.</summary>
    public PlanPeriod Period { get; private set; }

    /// <summary>أول يوم في الخطة.</summary>
    public DateOnly StartDate { get; private set; }

    /// <summary>آخر يوم في الخطة.</summary>
    public DateOnly EndDate { get; private set; }

    public PlanStatus Status { get; private set; }

    /// <summary>المشرف الذي أعدّ الخطة.</summary>
    public Guid PreparedById { get; private set; }

    /// <summary>اسم معدّ الخطة.</summary>
    public string PreparedByName { get; private set; } = null!;

    public DateTime? SubmittedAtUtc { get; private set; }

    public Guid? ReviewedById { get; private set; }

    public string? ReviewedByName { get; private set; }

    public DateTime? ReviewedAtUtc { get; private set; }

    public string? ReviewNote { get; private set; }

    /// <summary>وقت النشر للمندوب (UTC).</summary>
    public DateTime? PublishedAtUtc { get; private set; }

    public IReadOnlyCollection<RoutePlanStop> Stops => _stops.AsReadOnly();

    /// <summary>نهاية الفترة محسوبة من نوعها، فلا تُدخل يدوياً ولا تتعارض.</summary>
    public static (DateOnly Start, DateOnly End) RangeOf(PlanPeriod period, DateOnly start) => period switch
    {
        PlanPeriod.Daily => (start, start),
        PlanPeriod.Weekly => (start, start.AddDays(6)),
        _ => (new DateOnly(start.Year, start.Month, 1), new DateOnly(start.Year, start.Month, 1).AddMonths(1).AddDays(-1)),
    };

    public static RoutePlan Create(
        Guid companyId, Guid branchId, Guid repId, string repName, Guid? teamId, string title, PlanPeriod period, DateOnly start, Person preparedBy)
    {
        var (from, to) = RangeOf(period, start);
        return new RoutePlan(SequentialGuid.New())
        {
            CompanyId = companyId,
            BranchId = branchId,
            RepId = repId,
            RepName = repName,
            TeamId = teamId,
            Title = title.Trim(),
            Period = period,
            StartDate = from,
            EndDate = to,
            Status = PlanStatus.Draft,
            PreparedById = preparedBy.Id,
            PreparedByName = preparedBy.Name,
        };
    }

    public bool IsEditable => Status is PlanStatus.Draft or PlanStatus.Returned;

    /// <summary>استبدال زيارات الخطة. الترتيب داخل كل يوم يُعاد ترقيمه 1، 2، 3… حسب ما أرسلته الواجهة.</summary>
    public Result SetStops(IReadOnlyCollection<StopInput> stops, int maxDailyVisits)
    {
        if (!IsEditable)
        {
            return Result.Failure(PlanningErrors.NotEditable);
        }

        if (stops.Any(s => s.Date < StartDate || s.Date > EndDate))
        {
            return Result.Failure(PlanningErrors.StopOutOfRange);
        }

        if (stops.GroupBy(s => (s.Date, s.CustomerId)).Any(g => g.Count() > 1))
        {
            return Result.Failure(PlanningErrors.DuplicateStop);
        }

        var busiest = stops.GroupBy(s => s.Date).FirstOrDefault(g => g.Count() > maxDailyVisits);
        if (busiest is not null)
        {
            return Result.Failure(PlanningErrors.TooManyVisits(busiest.Key, maxDailyVisits));
        }

        _stops.Clear();
        foreach (var day in stops.GroupBy(s => s.Date))
        {
            var sequence = 1;
            foreach (var s in day.OrderBy(x => x.Sequence))
            {
                _stops.Add(new RoutePlanStop(SequentialGuid.New(), Id, s with { Sequence = sequence++ }));
            }
        }

        return Result.Success();
    }

    /// <summary>الرفع: للاعتماد إن اشترطته السياسة، وإلا تُنشر مباشرة.</summary>
    public Result Submit(bool requiresApproval, DateTime nowUtc)
    {
        if (!IsEditable)
        {
            return Result.Failure(PlanningErrors.NotEditable);
        }

        if (_stops.Count == 0)
        {
            return Result.Failure(PlanningErrors.EmptyPlan);
        }

        SubmittedAtUtc = nowUtc;
        ReviewNote = null;
        if (requiresApproval)
        {
            Status = PlanStatus.PendingApproval;
        }
        else
        {
            Publish(nowUtc);
        }

        return Result.Success();
    }

    public Result Approve(Person reviewer, string? note, DateTime nowUtc)
    {
        var check = EnsureReviewable(reviewer.Id);
        if (check.IsFailure)
        {
            return check;
        }

        Stamp(reviewer, note, nowUtc);
        Publish(nowUtc);
        return Result.Success();
    }

    public Result Return(Person reviewer, string reason, DateTime nowUtc)
    {
        var check = EnsureReviewable(reviewer.Id);
        if (check.IsFailure)
        {
            return check;
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(PlanningErrors.ReasonRequired);
        }

        Stamp(reviewer, reason, nowUtc);
        Status = PlanStatus.Returned;
        return Result.Success();
    }

    /// <summary>BR-02: من أعدّ الخطة لا يعتمدها.</summary>
    public Result EnsureReviewable(Guid reviewerId)
    {
        if (Status != PlanStatus.PendingApproval)
        {
            return Result.Failure(PlanningErrors.NotPending);
        }

        return reviewerId == PreparedById ? Result.Failure(PlanningErrors.SelfApproval) : Result.Success();
    }

    public bool Overlaps(DateOnly from, DateOnly to) => StartDate <= to && EndDate >= from;

    /// <summary>انتقل المندوب لفريق آخر: الخطة الجارية أو القادمة تنتقل لمشرفه الجديد (يعتمدها ويتابعها).</summary>
    public void MoveToTeam(Guid? teamId) => TeamId = teamId;

    private void Publish(DateTime nowUtc)
    {
        Status = PlanStatus.Published;
        PublishedAtUtc = nowUtc;
    }

    private void Stamp(Person reviewer, string? note, DateTime nowUtc)
    {
        ReviewedById = reviewer.Id;
        ReviewedByName = reviewer.Name;
        ReviewedAtUtc = nowUtc;
        ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }
}

/// <summary>محطة في خطة السير: عميل بترتيبه وغرض زيارته ووقتها المخطط.</summary>
public sealed class RoutePlanStop : Entity
{
    internal RoutePlanStop(Guid id, Guid planId, StopInput s)
        : base(id)
    {
        RoutePlanId = planId;
        Date = s.Date;
        Sequence = s.Sequence;
        CustomerId = s.CustomerId;
        CustomerCode = s.CustomerCode;
        CustomerName = s.CustomerName;
        Purpose = s.Purpose;
        PlannedTime = s.PlannedTime;
        Notes = string.IsNullOrWhiteSpace(s.Notes) ? null : s.Notes.Trim();
        Latitude = s.Latitude;
        Longitude = s.Longitude;
    }

    private RoutePlanStop()
    {
    }

    public Guid RoutePlanId { get; private set; }

    public DateOnly Date { get; private set; }

    /// <summary>ترتيب المحطة في يومها.</summary>
    public int Sequence { get; private set; }

    public Guid CustomerId { get; private set; }

    public string CustomerCode { get; private set; } = null!;

    public string CustomerName { get; private set; } = null!;

    /// <summary>غرض الزيارة.</summary>
    public VisitPurpose Purpose { get; private set; }

    /// <summary>الوقت المخطط للوصول (اختياري).</summary>
    public TimeOnly? PlannedTime { get; private set; }

    public string? Notes { get; private set; }

    public decimal? Latitude { get; private set; }

    public decimal? Longitude { get; private set; }
}
