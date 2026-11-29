using SmartRep.Field.Domain.Trips;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Domain.Alerts;

public enum AlertType
{
    OutsideGeofence = 0,
    MockLocation = 1,
    LateVisit = 2,
    RouteDeviation = 3,
    ImplausibleSpeed = 4,
    UnplannedVisit = 5,
}

public enum AlertSeverity
{
    Info = 0,
    Warning = 1,
    Critical = 2,
}

/// <summary>
/// تنبيه ميداني للمشرف (FR-20، BR-11): زيارة خارج النطاق، موقع محاكى، تأخر عن زيارة مخططة،
/// انحراف عن المسار، قفزة سرعة مستحيلة. يُدفع لحظياً ويبقى في السجل حتى يُطّلع عليه.
/// </summary>
public sealed class FieldAlert : AggregateRoot
{
    private FieldAlert(Guid id)
        : base(id)
    {
    }

    private FieldAlert()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TeamId { get; private set; }

    public Guid RepId { get; private set; }

    public string RepName { get; private set; } = null!;

    public Guid? TripId { get; private set; }

    public Guid? VisitId { get; private set; }

    public Guid? CustomerId { get; private set; }

    public AlertType Type { get; private set; }

    /// <summary>درجة خطورة التنبيه.</summary>
    public AlertSeverity Severity { get; private set; }

    /// <summary>نص التنبيه كما يظهر للمشرف.</summary>
    public string Message { get; private set; } = null!;

    public double? Latitude { get; private set; }

    public double? Longitude { get; private set; }

    /// <summary>وقت وقوع المخالفة (UTC).</summary>
    public DateTime OccurredAtUtc { get; private set; }

    /// <summary>المستخدم الذي اطّلع على التنبيه.</summary>
    public Guid? AcknowledgedById { get; private set; }

    /// <summary>اسم من اطّلع على التنبيه.</summary>
    public string? AcknowledgedByName { get; private set; }

    public DateTime? AcknowledgedAtUtc { get; private set; }

    public static FieldAlert Raise(
        RepRef rep, AlertType type, AlertSeverity severity, string message, DateTime nowUtc,
        Guid? tripId = null, Guid? visitId = null, Guid? customerId = null, double? latitude = null, double? longitude = null) =>
        new(SequentialGuid.New())
        {
            CompanyId = rep.CompanyId,
            BranchId = rep.BranchId,
            TeamId = rep.TeamId,
            RepId = rep.Id,
            RepName = rep.Name,
            TripId = tripId,
            VisitId = visitId,
            CustomerId = customerId,
            Type = type,
            Severity = severity,
            Message = message,
            Latitude = latitude,
            Longitude = longitude,
            OccurredAtUtc = nowUtc,
        };

    public Result Acknowledge(Guid userId, string name, DateTime nowUtc)
    {
        if (AcknowledgedAtUtc is not null)
        {
            return Result.Success();
        }

        AcknowledgedById = userId;
        AcknowledgedByName = name;
        AcknowledgedAtUtc = nowUtc;
        return Result.Success();
    }
}
