using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Domain.Trips;

public enum TripStatus
{
    Open = 0,
    Closed = 1,

    /// <summary>قدّم المندوب الإغلاق اليومي وفرق النقدية فوق التسامح: متوقفة بانتظار المشرف، ولا عمليات جديدة فيها.</summary>
    ClosingPending = 2,
}

/// <summary>المندوب كما يُحفظ مع الرحلة والزيارة والتنبيه (لقطة لحظة الحدث).</summary>
public sealed record RepRef(Guid Id, string Name, Guid CompanyId, Guid BranchId, Guid? TeamId);

/// <summary>عينة موقع من جهاز المندوب.</summary>
public sealed record GpsSample(DateTime RecordedAtUtc, double Latitude, double Longitude, double? AccuracyMeters, double? SpeedKmh, bool IsMocked);

/// <summary>نتيجة تسجيل نقطة: هل احتُسبت في المسافة، وهل هي مشبوهة.</summary>
public sealed record PointOutcome(GpsPoint Point, bool CountedInDistance, bool Suspicious);

/// <summary>
/// الرحلة اليومية (FR-17): تبدأ صباحاً وتُقفل مساءً، ولا تُسجَّل عملية ميدانية خارجها (BR-10).
/// المسافة تُجمع من نقاط التتبع فقط (BR-12) بعد استبعاد النقاط غير الدقيقة أو المحاكاة أو المستحيلة.
/// لا تخضع لسجل التدقيق العام: تتحدث مع كل دفعة نقاط، ونقاط التتبع نفسها هي السجل الثابت لها.
/// </summary>
public sealed class Trip : AggregateRoot
{
    /// <summary>نقاط أقل دقة من هذا لا تُحتسب في المسافة (تتذبذب داخل المدن).</summary>
    public const double MaxAccuracyForDistance = 75;

    /// <summary>سرعة مستحيلة لمندوب في المدينة: قفزة كهذه تعني موقعاً مزيفاً أو خطأ جهاز.</summary>
    public const double ImplausibleSpeedKmh = 160;

    private Trip(Guid id)
        : base(id)
    {
    }

    private Trip()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid RepId { get; private set; }

    public string RepName { get; private set; } = null!;

    public Guid? TeamId { get; private set; }

    public DateOnly Date { get; private set; }

    public TripStatus Status { get; private set; }

    /// <summary>وقت بدء الرحلة (UTC).</summary>
    public DateTime StartedAtUtc { get; private set; }

    /// <summary>وقت إغلاق الرحلة (UTC).</summary>
    public DateTime? ClosedAtUtc { get; private set; }

    /// <summary>المسافة المقطوعة بالمتر من النقاط السليمة.</summary>
    public double DistanceMeters { get; private set; }

    /// <summary>عدد نقاط الموقع المسجلة.</summary>
    public int PointsCount { get; private set; }

    /// <summary>عدد النقاط المشبوهة.</summary>
    public int SuspiciousPoints { get; private set; }

    /// <summary>خط عرض آخر نقطة (لعرض الخريطة اللحظية دون قراءة كل النقاط).</summary>
    public double? LastLatitude { get; private set; }

    /// <summary>خط طول آخر نقطة.</summary>
    public double? LastLongitude { get; private set; }

    /// <summary>وقت آخر نقطة (UTC).</summary>
    public DateTime? LastPointAtUtc { get; private set; }

    /// <summary>السرعة في آخر نقطة (كم/س).</summary>
    public double? LastSpeedKmh { get; private set; }

    /// <summary>عدد الزيارات المخططة لليوم لحظة البدء (لقياس الالتزام بالخطة).</summary>
    public int PlannedStops { get; private set; }

    /// <summary>عدد الزيارات في الرحلة.</summary>
    public int VisitsCount { get; private set; }

    public static Trip Start(RepRef rep, DateOnly date, DateTime nowUtc, int plannedStops) => new(SequentialGuid.New())
    {
        CompanyId = rep.CompanyId,
        BranchId = rep.BranchId,
        RepId = rep.Id,
        RepName = rep.Name,
        TeamId = rep.TeamId,
        Date = date,
        Status = TripStatus.Open,
        StartedAtUtc = nowUtc,
        PlannedStops = plannedStops,
    };

    /// <summary>
    /// تسجيل نقطة تتبع. النقاط القديمة (وصلت متأخرة بعد انقطاع) تُحفظ للمسار لكنها لا تغيّر «آخر موقع».
    /// </summary>
    public Result<PointOutcome> Record(GpsSample sample)
    {
        if (Status == TripStatus.Closed)
        {
            return FieldErrors.TripClosed;
        }

        if (!Geo.IsValid(sample.Latitude, sample.Longitude))
        {
            return FieldErrors.InvalidLocation;
        }

        var here = new GeoPoint(sample.Latitude, sample.Longitude);
        var counted = false;
        var suspicious = sample.IsMocked;
        var isLatest = LastPointAtUtc is null || sample.RecordedAtUtc >= LastPointAtUtc;

        if (isLatest && LastLatitude is { } lat && LastLongitude is { } lng && LastPointAtUtc is { } lastAt)
        {
            var meters = Geo.DistanceMeters(new GeoPoint(lat, lng), here);
            var hours = Math.Max((sample.RecordedAtUtc - lastAt).TotalHours, 1.0 / 3600);
            var speed = meters / 1000 / hours;
            if (speed > ImplausibleSpeedKmh && meters > 500)
            {
                suspicious = true;
            }

            if (!suspicious && (sample.AccuracyMeters ?? 0) <= MaxAccuracyForDistance)
            {
                DistanceMeters += meters;
                counted = true;
            }
        }

        var point = new GpsPoint(SequentialGuid.New(), Id, RepId, CompanyId, sample, suspicious);
        PointsCount++;
        if (suspicious)
        {
            SuspiciousPoints++;
        }

        if (isLatest)
        {
            LastLatitude = sample.Latitude;
            LastLongitude = sample.Longitude;
            LastPointAtUtc = sample.RecordedAtUtc;
            LastSpeedKmh = sample.SpeedKmh;
        }

        return new PointOutcome(point, counted, suspicious);
    }

    public void VisitRecorded() => VisitsCount++;

    /// <summary>BR-10: لا تُقفل الرحلة وفيها زيارة مفتوحة.</summary>
    public Result Close(DateTime nowUtc, bool hasOpenVisit)
    {
        if (Status == TripStatus.Closed)
        {
            return Result.Failure(FieldErrors.TripClosed);
        }

        if (hasOpenVisit)
        {
            return Result.Failure(FieldErrors.OpenVisitExists);
        }

        Status = TripStatus.Closed;
        ClosedAtUtc = nowUtc;
        return Result.Success();
    }

    /// <summary>
    /// إعلان إقفال الرحلة لمحرك الربحية: المسافة من نقاط التتبع وزيارات اليوم بمددها، فتُحمَّل التكاليف الميدانية الفعلية.
    /// </summary>
    public void AnnounceClosed(IReadOnlyList<VisitFact> visits)
    {
        if (Status == TripStatus.Closed)
        {
            Raise(ClosedFact(visits));
        }
    }

    /// <summary>حقيقة الرحلة المقفلة (تُبنى أيضاً للرحلات السابقة عند الاحتساب الأولي للربحية).</summary>
    public TripClosedEvent ClosedFact(IReadOnlyList<VisitFact> visits) =>
        new(Id, CompanyId, BranchId, TeamId, RepId, RepName, Date, Math.Round(DistanceMeters / 1000, 2), visits);

    /// <summary>الإغلاق اليومي بفرق يحتاج اعتماداً: تتوقف الرحلة (لا زيارات ولا بيع) حتى قرار المشرف (UC-19).</summary>
    public Result HoldForClosing(bool hasOpenVisit)
    {
        if (Status != TripStatus.Open)
        {
            return Result.Failure(FieldErrors.TripClosed);
        }

        if (hasOpenVisit)
        {
            return Result.Failure(FieldErrors.OpenVisitExists);
        }

        Status = TripStatus.ClosingPending;
        return Result.Success();
    }

    /// <summary>أعاد المشرف الإغلاق للتصحيح: تعود الرحلة مفتوحة ليعيد المندوب العد ويقدّم من جديد.</summary>
    public void ReopenForCorrection()
    {
        if (Status == TripStatus.ClosingPending)
        {
            Status = TripStatus.Open;
        }
    }
}

/// <summary>نقطة تتبع: سجل إضافة فقط، لا يُعدَّل ولا يُحذف (يُؤرشف دورياً حسب سياسة الاحتفاظ NFR-11).</summary>
public sealed class GpsPoint : Entity
{
    internal GpsPoint(Guid id, Guid tripId, Guid repId, Guid companyId, GpsSample s, bool suspicious)
        : base(id)
    {
        TripId = tripId;
        RepId = repId;
        CompanyId = companyId;
        RecordedAtUtc = s.RecordedAtUtc;
        Latitude = s.Latitude;
        Longitude = s.Longitude;
        AccuracyMeters = s.AccuracyMeters;
        SpeedKmh = s.SpeedKmh;
        IsMocked = s.IsMocked;
        IsSuspicious = suspicious;
    }

    private GpsPoint()
    {
    }

    public Guid TripId { get; private set; }

    public Guid RepId { get; private set; }

    public Guid CompanyId { get; private set; }

    /// <summary>وقت التقاط النقطة على الجهاز (UTC).</summary>
    public DateTime RecordedAtUtc { get; private set; }

    public double Latitude { get; private set; }

    public double Longitude { get; private set; }

    /// <summary>دقة الموقع بالمتر كما يقدّرها الجهاز.</summary>
    public double? AccuracyMeters { get; private set; }

    /// <summary>السرعة لحظة الالتقاط (كم/س).</summary>
    public double? SpeedKmh { get; private set; }

    /// <summary>هل أبلغ الجهاز أن الموقع محاكى (تطبيق تزييف)؟</summary>
    public bool IsMocked { get; private set; }

    /// <summary>نقطة مشبوهة: قفزة مستحيلة عن النقطة السابقة أو موقع محاكى.</summary>
    public bool IsSuspicious { get; private set; }
}
