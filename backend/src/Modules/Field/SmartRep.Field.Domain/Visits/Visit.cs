using SmartRep.Field.Domain.Trips;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Domain.Visits;

public enum VisitStatus
{
    Open = 0,
    Completed = 1,
}

/// <summary>نتيجة الزيارة كما يختارها المندوب عند الانصراف.</summary>
public enum VisitOutcome
{
    Sale = 0,
    Collection = 1,
    NoOrder = 2,
    ShopClosed = 3,
    Other = 4,
}

/// <summary>العميل كما يُحفظ مع الزيارة، مع موقعه ونطاقه لحظة الزيارة.</summary>
public sealed record VisitCustomer(Guid Id, string Code, string Name, double Latitude, double Longitude, int GeofenceMeters);

/// <summary>
/// الزيارة (FR-19): عند فتحها يُقارن موقع المندوب بالنطاق الجغرافي للعميل.
/// خارج النطاق = لا تُرفض، بل تُسجَّل استثناءً بسبب معتمد يظهر للمشرف (BR-11).
/// زمن الزيارة من الوصول إلى الانصراف (FR-21).
/// </summary>
public sealed class Visit : AuditableAggregateRoot
{
    private Visit(Guid id)
        : base(id)
    {
    }

    private Visit()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid TripId { get; private set; }

    public Guid RepId { get; private set; }

    public string RepName { get; private set; } = null!;

    public Guid? TeamId { get; private set; }

    public Guid CustomerId { get; private set; }

    public string CustomerCode { get; private set; } = null!;

    public string CustomerName { get; private set; } = null!;

    /// <summary>هل الزيارة ضمن خطة اليوم المنشورة.</summary>
    public bool Planned { get; private set; }

    /// <summary>ترتيب العميل في خطة السير إن كانت الزيارة مخططة.</summary>
    public int? PlannedSequence { get; private set; }

    /// <summary>وقت تسجيل الوصول (UTC).</summary>
    public DateTime CheckInAtUtc { get; private set; }

    /// <summary>خط عرض موقع المندوب عند الوصول.</summary>
    public double CheckInLatitude { get; private set; }

    /// <summary>خط طول موقع المندوب عند الوصول.</summary>
    public double CheckInLongitude { get; private set; }

    /// <summary>دقة الموقع عند الوصول بالمتر.</summary>
    public double? AccuracyMeters { get; private set; }

    /// <summary>المسافة بين المندوب والعميل عند الوصول.</summary>
    public double DistanceMeters { get; private set; }

    /// <summary>نصف قطر النطاق الجغرافي للعميل وقت الزيارة بالمتر.</summary>
    public int GeofenceMeters { get; private set; }

    /// <summary>هل كان المندوب داخل نطاق العميل عند الوصول؟</summary>
    public bool WithinGeofence { get; private set; }

    /// <summary>هل كان الموقع محاكى عند الوصول؟</summary>
    public bool IsMockedLocation { get; private set; }

    /// <summary>سبب الوصول خارج النطاق (إلزامي حينها).</summary>
    public string? ExceptionReason { get; private set; }

    /// <summary>وقت المغادرة (UTC).</summary>
    public DateTime? CheckOutAtUtc { get; private set; }

    /// <summary>مدة الزيارة بالدقائق.</summary>
    public int? DurationMinutes { get; private set; }

    /// <summary>نتيجة الزيارة.</summary>
    public VisitOutcome? Outcome { get; private set; }

    public string? Notes { get; private set; }

    public VisitStatus Status { get; private set; }

    /// <summary>الزيارة استثناء يراه المشرف: خارج النطاق أو بموقع محاكى.</summary>
    public bool IsException => !WithinGeofence || IsMockedLocation;

    public static Result<Visit> CheckIn(
        Trip trip, VisitCustomer customer, GpsSample position, bool planned, int? plannedSequence, string? exceptionReason)
    {
        if (trip.Status != TripStatus.Open)
        {
            return FieldErrors.NoOpenTrip;
        }

        if (!Geo.IsValid(position.Latitude, position.Longitude))
        {
            return FieldErrors.InvalidLocation;
        }

        var distance = Geo.DistanceMeters(new GeoPoint(position.Latitude, position.Longitude), new GeoPoint(customer.Latitude, customer.Longitude));

        // الدقة الضعيفة تُعطي المندوب هامشاً بقدرها، فلا يُظلم بسبب جهازه
        var within = distance <= customer.GeofenceMeters + Math.Min(position.AccuracyMeters ?? 0, 100);

        // BR-11: خارج النطاق يحتاج سبباً، والموقع المحاكى يُعلَّم استثناءً دائماً
        if ((!within || position.IsMocked) && string.IsNullOrWhiteSpace(exceptionReason))
        {
            return FieldErrors.OutsideGeofenceReasonRequired;
        }

        return new Visit(SequentialGuid.New())
        {
            CompanyId = trip.CompanyId,
            BranchId = trip.BranchId,
            TripId = trip.Id,
            RepId = trip.RepId,
            RepName = trip.RepName,
            TeamId = trip.TeamId,
            CustomerId = customer.Id,
            CustomerCode = customer.Code,
            CustomerName = customer.Name,
            Planned = planned,
            PlannedSequence = plannedSequence,
            CheckInAtUtc = position.RecordedAtUtc,
            CheckInLatitude = position.Latitude,
            CheckInLongitude = position.Longitude,
            AccuracyMeters = position.AccuracyMeters,
            DistanceMeters = Math.Round(distance, 1),
            GeofenceMeters = customer.GeofenceMeters,
            WithinGeofence = within,
            IsMockedLocation = position.IsMocked,
            ExceptionReason = within && !position.IsMocked ? null : exceptionReason!.Trim(),
            Status = VisitStatus.Open,
        };
    }

    public Result CheckOut(VisitOutcome outcome, string? notes, DateTime nowUtc)
    {
        if (Status == VisitStatus.Completed)
        {
            return Result.Failure(FieldErrors.VisitAlreadyClosed);
        }

        Status = VisitStatus.Completed;
        CheckOutAtUtc = nowUtc;
        DurationMinutes = Math.Max(0, (int)Math.Round((nowUtc - CheckInAtUtc).TotalMinutes));
        Outcome = outcome;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        return Result.Success();
    }
}
