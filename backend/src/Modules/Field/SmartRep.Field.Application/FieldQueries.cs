using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Application.Shared;
using SmartRep.Field.Domain;
using SmartRep.Field.Domain.Alerts;
using SmartRep.Field.Domain.Trips;
using SmartRep.Field.Domain.Visits;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Application;

// ============================================================================
// استعلامات الميدان: يوم المندوب، خريطة الفريق اللحظية (FR-22)، سجل الرحلات بمساراتها،
// الزيارات واستثناءاتها، والتنبيهات. المسافة والأزمنة كلها من نقاط التتبع (FR-21، BR-12).
// ============================================================================

public sealed record TripSummary(
    Guid Id, Guid RepId, string RepName, DateOnly Date, TripStatus Status, DateTime StartedAtUtc, DateTime? ClosedAtUtc,
    double DistanceKm, int Visits, int PlannedStops, int PlannedVisited, int? AdherencePercent, int Exceptions, int WorkMinutes, int VisitMinutes, int SuspiciousPoints);

public sealed record VisitResponse(
    Guid Id, Guid TripId, Guid RepId, string RepName, Guid CustomerId, string CustomerCode, string CustomerName, bool Planned, int? PlannedSequence,
    DateTime CheckInAtUtc, DateTime? CheckOutAtUtc, int? DurationMinutes, double DistanceMeters, int GeofenceMeters, bool WithinGeofence,
    bool IsMockedLocation, string? ExceptionReason, VisitOutcome? Outcome, string? Notes, VisitStatus Status, double Latitude, double Longitude);

public sealed record PathPoint(double Lat, double Lng, DateTime AtUtc, double? SpeedKmh, bool Suspicious);

public sealed record StopView(Guid CustomerId, string CustomerName, int Sequence, TimeOnly? PlannedTime, double? Latitude, double? Longitude, string State, Guid? VisitId);

public sealed record TripDetail(TripSummary Trip, IReadOnlyList<PathPoint> Path, IReadOnlyList<VisitResponse> Visits, IReadOnlyList<StopView> Plan, IReadOnlyList<AlertResponse> Alerts);

public sealed record FieldCustomer(Guid Id, string Code, string Name, double? Latitude, double? Longitude, int GeofenceMeters, string? Address);

public sealed record MyFieldDay(
    DateOnly Date, TripSummary? Trip, VisitResponse? OpenVisit, IReadOnlyList<StopView> Plan, IReadOnlyList<VisitResponse> Visits,
    IReadOnlyList<FieldCustomer> Customers, int GpsIntervalSeconds);

public sealed record RepLive(
    Guid RepId, string Name, Guid? TeamId, Guid? TripId, string State, double? Latitude, double? Longitude, DateTime? LastAtUtc, double? SpeedKmh,
    double DistanceKm, int VisitsDone, int Planned, int? AdherencePercent, string? CurrentCustomer, int OpenAlerts, DateTime? StartedAtUtc, DateTime? ClosedAtUtc);

public sealed record TeamLive(
    DateOnly Date, int ActiveReps, int InVisit, int Finished, int NotStarted, int VisitsDone, int Planned, double DistanceKm, int OpenAlerts, int Exceptions,
    IReadOnlyList<RepLive> Reps, IReadOnlyList<AlertResponse> Alerts, IReadOnlyList<FieldActivity> Activity);

public sealed record OutcomeCount(VisitOutcome Outcome, int Count);

public sealed record VisitStats(int Total, int Exceptions, int Planned, int Unplanned, double? AverageMinutes, IReadOnlyList<OutcomeCount> ByOutcome);

internal static class FieldMapping
{
    public static VisitResponse Visit(Visit v) => new(
        v.Id, v.TripId, v.RepId, v.RepName, v.CustomerId, v.CustomerCode, v.CustomerName, v.Planned, v.PlannedSequence,
        v.CheckInAtUtc, v.CheckOutAtUtc, v.DurationMinutes, v.DistanceMeters, v.GeofenceMeters, v.WithinGeofence,
        v.IsMockedLocation, v.ExceptionReason, v.Outcome, v.Notes, v.Status, v.CheckInLatitude, v.CheckInLongitude);

    public static TripSummary Trip(Trip t, IReadOnlyCollection<Visit> visits, DateTime nowUtc)
    {
        var plannedVisited = visits.Where(v => v.Planned).Select(v => v.CustomerId).Distinct().Count();
        var end = t.ClosedAtUtc ?? (t.Status == TripStatus.Open ? nowUtc : t.LastPointAtUtc ?? t.StartedAtUtc);
        return new TripSummary(
            t.Id, t.RepId, t.RepName, t.Date, t.Status, t.StartedAtUtc, t.ClosedAtUtc, Math.Round(t.DistanceMeters / 1000, 2),
            visits.Count, t.PlannedStops, plannedVisited, t.PlannedStops > 0 ? (int)Math.Round(100.0 * plannedVisited / t.PlannedStops) : null,
            visits.Count(v => v.IsException), (int)Math.Max(0, (end - t.StartedAtUtc).TotalMinutes), visits.Sum(v => v.DurationMinutes ?? 0), t.SuspiciousPoints);
    }

    public static IReadOnlyList<StopView> Plan(IReadOnlyList<PlannedStop> plan, IReadOnlyCollection<Visit> visits) =>
        plan.Select(s =>
        {
            var visit = visits.Where(v => v.CustomerId == s.CustomerId).OrderByDescending(v => v.CheckInAtUtc).FirstOrDefault();
            var state = visit is null ? "Pending" : visit.Status == VisitStatus.Open ? "InProgress" : "Done";
            return new StopView(s.CustomerId, s.CustomerName, s.Sequence, s.PlannedTime, (double?)s.Latitude, (double?)s.Longitude, state, visit?.Id);
        }).ToList();

    /// <summary>تخفيف نقاط المسار للعرض (أقصى عدد ثابت) مع الإبقاء على الأولى والأخيرة.</summary>
    public static IReadOnlyList<PathPoint> Downsample(IReadOnlyList<PathPoint> points, int max)
    {
        if (points.Count <= max)
        {
            return points;
        }

        var step = (double)(points.Count - 1) / (max - 1);
        return Enumerable.Range(0, max).Select(i => points[(int)Math.Round(i * step)]).ToList();
    }
}

// ---------------------------------------------------------------------------

/// <summary>يوم المندوب: رحلته، زيارته المفتوحة، خطة اليوم بحالة كل عميل، وعملاؤه للزيارات غير المخططة.</summary>
public sealed record GetMyFieldDayQuery : IQuery<MyFieldDay>;

internal sealed class GetMyFieldDayHandler(
    IFieldDbContext db, FieldAccess access, IPlanDirectory plans, ICustomerDirectory customers, IPolicyProvider policies, TimeProvider time)
    : IQueryHandler<GetMyFieldDayQuery, MyFieldDay>
{
    public async Task<Result<MyFieldDay>> Handle(GetMyFieldDayQuery query, CancellationToken cancellationToken)
    {
        var me = access.Me();
        if (me.IsFailure)
        {
            return me.Error;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var today = BusinessClock.Today(time);

        // الرحلة المفتوحة (حتى لو بدأت أمس ولم تُقفل) وإلا رحلة اليوم
        var trip = await db.Trips.AsNoTracking().Where(t => t.RepId == me.Value.Id && (t.Status != TripStatus.Closed || t.Date == today))
            // الحالة مخزنة نصاً، فترتيبها أبجدي (Closed قبل Open)؛ نقدّم غير المقفلة صراحةً
            .OrderBy(t => t.Status == TripStatus.Closed ? 1 : 0).ThenByDescending(t => t.StartedAtUtc).FirstOrDefaultAsync(cancellationToken);
        List<Visit> visits = trip is null ? [] : await db.Visits.AsNoTracking().Where(v => v.TripId == trip.Id).OrderBy(v => v.CheckInAtUtc).ToListAsync(cancellationToken);
        var plan = await plans.GetDayStopsAsync(me.Value.Id, trip?.Date ?? today, cancellationToken);
        var mine = await customers.GetRepCustomersAsync(me.Value.Id, cancellationToken);
        var geofence = await policies.GetIntAsync(PolicyKeys.VisitGeofenceMeters, 150, cancellationToken);
        var interval = await policies.GetIntAsync(PolicyKeys.GpsIntervalSeconds, 60, cancellationToken);

        return new MyFieldDay(
            trip?.Date ?? today,
            trip is null ? null : FieldMapping.Trip(trip, visits, now),
            visits.Where(v => v.Status == VisitStatus.Open).Select(FieldMapping.Visit).FirstOrDefault(),
            FieldMapping.Plan(plan, visits),
            visits.Select(FieldMapping.Visit).ToList(),
            mine.Select(c => new FieldCustomer(c.Id, c.Code, c.Name, (double?)c.Latitude, (double?)c.Longitude, c.GeofenceMeters ?? geofence, c.Address)).ToList(),
            interval);
    }
}

/// <summary>خريطة الفريق اللحظية (FR-22): موقع وحالة كل مندوب، والتزامه بالخطة، وآخر الأحداث والتنبيهات.</summary>
public sealed record GetTeamLiveQuery(DateOnly? Date) : IQuery<TeamLive>;

internal sealed class GetTeamLiveHandler(IFieldDbContext db, FieldAccess access, IPlanDirectory plans, TimeProvider time) : IQueryHandler<GetTeamLiveQuery, TeamLive>
{
    public async Task<Result<TeamLive>> Handle(GetTeamLiveQuery query, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var date = query.Date ?? BusinessClock.Today(time);
        var reps = await access.RepsInScopeAsync(cancellationToken);
        var repIds = reps.Select(r => r.Id).ToList();

        var trips = await db.Trips.AsNoTracking().Where(t => t.Date == date || t.Status == TripStatus.Open).ToListAsync(cancellationToken);
        var tripIds = trips.Select(t => t.Id).ToList();
        var visits = await db.Visits.AsNoTracking().Where(v => tripIds.Contains(v.TripId)).ToListAsync(cancellationToken);
        var alerts = await db.Alerts.AsNoTracking().Where(a => a.AcknowledgedAtUtc == null && a.OccurredAtUtc >= now.AddDays(-1))
            .OrderByDescending(a => a.OccurredAtUtc).Take(50).ToListAsync(cancellationToken);
        var planned = (await plans.GetDayStopsAsync(repIds, date, cancellationToken)).GroupBy(x => x.RepId).ToDictionary(g => g.Key, g => g.Count());

        var live = reps.Select(r =>
        {
            var trip = trips.Where(t => t.RepId == r.Id).OrderBy(t => t.Status == TripStatus.Closed ? 1 : 0).ThenByDescending(t => t.StartedAtUtc).FirstOrDefault();
            List<Visit> own = trip is null ? [] : visits.Where(v => v.TripId == trip.Id).ToList();
            var open = own.FirstOrDefault(v => v.Status == VisitStatus.Open);
            var plannedCount = planned.GetValueOrDefault(r.Id, trip?.PlannedStops ?? 0);
            var plannedVisited = own.Where(v => v.Planned).Select(v => v.CustomerId).Distinct().Count();
            return new RepLive(
                r.Id, r.FullName, r.TeamId, trip?.Id, TrackingMonitor.StateOf(trip, open is not null, now), trip?.LastLatitude, trip?.LastLongitude,
                trip?.LastPointAtUtc, trip?.LastSpeedKmh, Math.Round((trip?.DistanceMeters ?? 0) / 1000, 2), own.Count, plannedCount,
                plannedCount > 0 ? (int)Math.Round(100.0 * plannedVisited / plannedCount) : null,
                open?.CustomerName, alerts.Count(a => a.RepId == r.Id), trip?.StartedAtUtc, trip?.ClosedAtUtc);
        }).ToList();

        var activity = visits.SelectMany(v => new[]
            {
                new FieldActivity(v.RepId, v.RepName, "CheckIn", v.CustomerName, v.WithinGeofence, v.CheckInAtUtc),
                v.CheckOutAtUtc is { } outAt ? new FieldActivity(v.RepId, v.RepName, "CheckOut", v.CustomerName, null, outAt) : null,
            })
            .Concat(trips.Select(t => new FieldActivity(t.RepId, t.RepName, "TripStarted", null, null, t.StartedAtUtc)))
            .Concat(trips.Where(t => t.ClosedAtUtc.HasValue).Select(t => new FieldActivity(t.RepId, t.RepName, "TripClosed", null, null, t.ClosedAtUtc!.Value)))
            .OfType<FieldActivity>()
            .Where(a => repIds.Contains(a.RepId))
            .OrderByDescending(a => a.AtUtc).Take(30).ToList();

        return new TeamLive(
            date,
            live.Count(r => r.State is "Moving" or "Stopped" or "InVisit"),
            live.Count(r => r.State == "InVisit"),
            live.Count(r => r.State == "Finished"),
            live.Count(r => r.State == "NotStarted"),
            live.Sum(r => r.VisitsDone),
            live.Sum(r => r.Planned),
            Math.Round(live.Sum(r => r.DistanceKm), 1),
            alerts.Count,
            visits.Count(v => v.IsException),
            live,
            alerts.Select(AlertMapping.ToResponse).ToList(),
            activity);
    }
}

public sealed record GetTripsQuery(PageRequest Page, Guid? RepId, DateOnly? From, DateOnly? To) : IQuery<PagedResult<TripSummary>>;

internal sealed class GetTripsHandler(IFieldDbContext db, TimeProvider time) : IQueryHandler<GetTripsQuery, PagedResult<TripSummary>>
{
    public async Task<Result<PagedResult<TripSummary>>> Handle(GetTripsQuery query, CancellationToken cancellationToken)
    {
        var trips = db.Trips.AsNoTracking();
        if (query.RepId is { } repId)
        {
            trips = trips.Where(t => t.RepId == repId);
        }

        if (query.From is { } from)
        {
            trips = trips.Where(t => t.Date >= from);
        }

        if (query.To is { } to)
        {
            trips = trips.Where(t => t.Date <= to);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            trips = trips.Where(t => t.RepName.Contains(term));
        }

        var total = await trips.CountAsync(cancellationToken);
        var rows = await trips.OrderByDescending(t => t.Date).ThenBy(t => t.RepName).Skip(query.Page.Skip).Take(query.Page.SafePageSize).ToListAsync(cancellationToken);
        var ids = rows.Select(r => r.Id).ToList();
        var visits = await db.Visits.AsNoTracking().Where(v => ids.Contains(v.TripId)).ToListAsync(cancellationToken);
        var now = time.GetUtcNow().UtcDateTime;

        return new PagedResult<TripSummary>(
            rows.Select(t => FieldMapping.Trip(t, visits.Where(v => v.TripId == t.Id).ToList(), now)).ToList(),
            query.Page.SafePage, query.Page.SafePageSize, total);
    }
}

public sealed record GetTripQuery(Guid Id) : IQuery<TripDetail>;

internal sealed class GetTripHandler(IFieldDbContext db, IPlanDirectory plans, TimeProvider time) : IQueryHandler<GetTripQuery, TripDetail>
{
    public async Task<Result<TripDetail>> Handle(GetTripQuery query, CancellationToken cancellationToken)
    {
        var trip = await db.Trips.AsNoTracking().FirstOrDefaultAsync(t => t.Id == query.Id, cancellationToken);
        if (trip is null)
        {
            return FieldErrors.TripNotFound;
        }

        var visits = await db.Visits.AsNoTracking().Where(v => v.TripId == trip.Id).OrderBy(v => v.CheckInAtUtc).ToListAsync(cancellationToken);
        var points = await db.GpsPoints.AsNoTracking().Where(p => p.TripId == trip.Id).OrderBy(p => p.RecordedAtUtc)
            .Select(p => new PathPoint(p.Latitude, p.Longitude, p.RecordedAtUtc, p.SpeedKmh, p.IsSuspicious))
            .ToListAsync(cancellationToken);
        var alerts = await db.Alerts.AsNoTracking().Where(a => a.TripId == trip.Id).OrderBy(a => a.OccurredAtUtc).ToListAsync(cancellationToken);
        var plan = await plans.GetDayStopsAsync(trip.RepId, trip.Date, cancellationToken);

        return new TripDetail(
            FieldMapping.Trip(trip, visits, time.GetUtcNow().UtcDateTime),
            FieldMapping.Downsample(points, 1500),
            visits.Select(FieldMapping.Visit).ToList(),
            FieldMapping.Plan(plan, visits),
            alerts.Select(AlertMapping.ToResponse).ToList());
    }
}

public sealed record GetVisitsQuery(PageRequest Page, Guid? RepId, Guid? CustomerId, bool ExceptionsOnly, DateOnly? From, DateOnly? To) : IQuery<PagedResult<VisitResponse>>;

internal sealed class GetVisitsHandler(IFieldDbContext db) : IQueryHandler<GetVisitsQuery, PagedResult<VisitResponse>>
{
    public async Task<Result<PagedResult<VisitResponse>>> Handle(GetVisitsQuery query, CancellationToken cancellationToken)
    {
        var visits = VisitFilters.Apply(db.Visits.AsNoTracking(), query.RepId, query.CustomerId, query.From, query.To);
        if (query.ExceptionsOnly)
        {
            visits = visits.Where(v => !v.WithinGeofence || v.IsMockedLocation);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            visits = visits.Where(v => v.CustomerName.Contains(term) || v.RepName.Contains(term) || v.CustomerCode.Contains(term));
        }

        var total = await visits.CountAsync(cancellationToken);
        var rows = await visits.OrderByDescending(v => v.CheckInAtUtc).Skip(query.Page.Skip).Take(query.Page.SafePageSize).ToListAsync(cancellationToken);
        return new PagedResult<VisitResponse>(rows.Select(FieldMapping.Visit).ToList(), query.Page.SafePage, query.Page.SafePageSize, total);
    }
}

internal static class VisitFilters
{
    public static IQueryable<Visit> Apply(IQueryable<Visit> visits, Guid? repId, Guid? customerId, DateOnly? from, DateOnly? to)
    {
        if (repId is { } r)
        {
            visits = visits.Where(v => v.RepId == r);
        }

        if (customerId is { } c)
        {
            visits = visits.Where(v => v.CustomerId == c);
        }

        if (from is { } f)
        {
            var start = f.ToDateTime(TimeOnly.MinValue).AddHours(-3);
            visits = visits.Where(v => v.CheckInAtUtc >= start);
        }

        if (to is { } t)
        {
            var end = t.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
            visits = visits.Where(v => v.CheckInAtUtc < end);
        }

        return visits;
    }
}

public sealed record GetVisitStatsQuery(Guid? RepId, DateOnly? From, DateOnly? To) : IQuery<VisitStats>;

internal sealed class GetVisitStatsHandler(IFieldDbContext db) : IQueryHandler<GetVisitStatsQuery, VisitStats>
{
    public async Task<Result<VisitStats>> Handle(GetVisitStatsQuery query, CancellationToken cancellationToken)
    {
        var rows = await VisitFilters.Apply(db.Visits.AsNoTracking(), query.RepId, null, query.From, query.To)
            .Select(v => new { v.WithinGeofence, v.IsMockedLocation, v.Planned, v.DurationMinutes, v.Outcome })
            .ToListAsync(cancellationToken);
        var durations = rows.Where(r => r.DurationMinutes.HasValue).Select(r => r.DurationMinutes!.Value).ToList();

        return new VisitStats(
            rows.Count,
            rows.Count(r => !r.WithinGeofence || r.IsMockedLocation),
            rows.Count(r => r.Planned),
            rows.Count(r => !r.Planned),
            durations.Count > 0 ? Math.Round(durations.Average(), 1) : null,
            rows.Where(r => r.Outcome.HasValue).GroupBy(r => r.Outcome!.Value).Select(g => new OutcomeCount(g.Key, g.Count())).ToList());
    }
}

public sealed record GetAlertsQuery(PageRequest Page, bool? Unacknowledged, AlertType? Type) : IQuery<PagedResult<AlertResponse>>;

internal sealed class GetAlertsHandler(IFieldDbContext db) : IQueryHandler<GetAlertsQuery, PagedResult<AlertResponse>>
{
    public async Task<Result<PagedResult<AlertResponse>>> Handle(GetAlertsQuery query, CancellationToken cancellationToken)
    {
        var alerts = db.Alerts.AsNoTracking();
        if (query.Unacknowledged == true)
        {
            alerts = alerts.Where(a => a.AcknowledgedAtUtc == null);
        }

        if (query.Type is { } type)
        {
            alerts = alerts.Where(a => a.Type == type);
        }

        var total = await alerts.CountAsync(cancellationToken);
        var rows = await alerts.OrderByDescending(a => a.OccurredAtUtc).Skip(query.Page.Skip).Take(query.Page.SafePageSize).ToListAsync(cancellationToken);
        return new PagedResult<AlertResponse>(rows.Select(AlertMapping.ToResponse).ToList(), query.Page.SafePage, query.Page.SafePageSize, total);
    }
}
