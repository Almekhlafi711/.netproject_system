using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Domain;
using SmartRep.Field.Domain.Alerts;
using SmartRep.Field.Domain.Trips;
using SmartRep.Field.Domain.Visits;
using SmartRep.SharedKernel.Policies;

namespace SmartRep.Field.Application.Shared;

/// <summary>
/// رصد الانحراف والتأخر (FR-20): يُستدعى بعد كل دفعة نقاط تتبع، فيقارن موقع المندوب وزياراته بخطة اليوم.
///  - التأخر: تجاوز موعد زيارة مخططة بأكثر من مهلة السياسة دون زيارة العميل.
///  - الانحراف: الابتعاد عن كل عملاء خطة اليوم أكثر من مسافة السياسة.
/// كل تنبيه يُرسل مرة واحدة (لا يتكرر مع كل نقطة)، ويُدفع للمشرف لحظياً.
/// </summary>
public sealed class TrackingMonitor(IFieldDbContext db, IFieldRealtime realtime, IPolicyProvider policies)
{
    public async Task<IReadOnlyList<FieldAlert>> EvaluateAsync(Trip trip, IReadOnlyList<PlannedStop> plan, DateTime nowUtc, CancellationToken cancellationToken)
    {
        if (plan.Count == 0 || trip.Status != TripStatus.Open)
        {
            return [];
        }

        var rep = new RepRef(trip.RepId, trip.RepName, trip.CompanyId, trip.BranchId, trip.TeamId);
        var visited = await db.Visits.AsNoTracking().Where(v => v.TripId == trip.Id).Select(v => v.CustomerId).ToListAsync(cancellationToken);
        var existing = await db.Alerts.AsNoTracking()
            .Where(a => a.TripId == trip.Id && (a.Type == AlertType.LateVisit || a.Type == AlertType.RouteDeviation))
            .Select(a => new { a.Type, a.CustomerId, a.OccurredAtUtc })
            .ToListAsync(cancellationToken);
        var raised = new List<FieldAlert>();

        // التأخر عن الزيارات المخططة
        var lateMinutes = await policies.GetIntAsync(PolicyKeys.LateVisitMinutes, 30, cancellationToken);
        var localNow = BusinessClock.Local(nowUtc);
        foreach (var stop in plan.Where(s => s.PlannedTime.HasValue && !visited.Contains(s.CustomerId)))
        {
            var due = trip.Date.ToDateTime(stop.PlannedTime!.Value).AddMinutes(lateMinutes);
            if (localNow > due && !existing.Any(a => a.Type == AlertType.LateVisit && a.CustomerId == stop.CustomerId))
            {
                raised.Add(FieldAlert.Raise(rep, AlertType.LateVisit, AlertSeverity.Warning,
                    $"تأخر عن زيارة «{stop.CustomerName}» المخططة الساعة {stop.PlannedTime:HH\\:mm} بأكثر من {lateMinutes} دقيقة.",
                    nowUtc, trip.Id, customerId: stop.CustomerId));
            }
        }

        // الانحراف عن المسار: بعيد عن كل عملاء الخطة، ولا تنبيه انحراف خلال آخر 30 دقيقة
        var deviation = await policies.GetIntAsync(PolicyKeys.DeviationAlertMeters, 1000, cancellationToken);
        var located = plan.Where(s => s.Latitude.HasValue && s.Longitude.HasValue).ToList();
        if (located.Count > 0 && trip.LastLatitude is { } lat && trip.LastLongitude is { } lng)
        {
            var here = new GeoPoint(lat, lng);
            var nearest = located.Min(s => Geo.DistanceMeters(here, new GeoPoint((double)s.Latitude!.Value, (double)s.Longitude!.Value)));
            var recent = existing.Any(a => a.Type == AlertType.RouteDeviation && a.OccurredAtUtc > nowUtc.AddMinutes(-30));
            var inVisit = await db.Visits.AnyAsync(v => v.TripId == trip.Id && v.Status == VisitStatus.Open, cancellationToken);
            if (nearest > deviation && !recent && !inVisit)
            {
                raised.Add(FieldAlert.Raise(rep, AlertType.RouteDeviation, AlertSeverity.Info,
                    $"ابتعد {nearest / 1000:0.0} كم عن أقرب عميل في خطة اليوم.", nowUtc, trip.Id, latitude: lat, longitude: lng));
            }
        }

        if (raised.Count > 0)
        {
            db.Alerts.AddRange(raised);
            await db.SaveChangesAsync(cancellationToken);
            foreach (var alert in raised)
            {
                await realtime.AlertAsync(AlertMapping.Address(trip), AlertMapping.ToResponse(alert), cancellationToken);
            }
        }

        return raised;
    }

    /// <summary>حالة المندوب على الخريطة من آخر نقطة وزيارته المفتوحة.</summary>
    public static string StateOf(Trip? trip, bool inVisit, DateTime nowUtc) => trip switch
    {
        null => "NotStarted",
        { Status: TripStatus.Closed } => "Finished",
        _ when inVisit => "InVisit",
        { LastPointAtUtc: { } at } when nowUtc - at > TimeSpan.FromMinutes(15) => "Offline",
        { LastSpeedKmh: > 3 } => "Moving",
        _ => "Stopped",
    };
}
