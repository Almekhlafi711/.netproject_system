using FluentValidation;
using Microsoft.EntityFrameworkCore;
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
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Application;

// ============================================================================
// أوامر المندوب الميدانية: بدء الرحلة ← نقاط التتبع ← وصول/انصراف لكل زيارة ← إقفال الرحلة.
// كل أمر يدفع حدثاً لحظياً لخريطة المشرف.
// ============================================================================

public sealed record PositionInput(double Latitude, double Longitude, double? AccuracyMeters, double? SpeedKmh, bool IsMocked, DateTime? RecordedAtUtc = null)
{
    public GpsSample ToSample(DateTime nowUtc)
    {
        // لا نقبل وقتاً مستقبلياً من الجهاز، ولا أقدم من يوم (نقاط عالقة)
        var at = RecordedAtUtc is { } t && t <= nowUtc.AddMinutes(1) && t >= nowUtc.AddDays(-1) ? DateTime.SpecifyKind(t, DateTimeKind.Utc) : nowUtc;
        return new GpsSample(at, Latitude, Longitude, AccuracyMeters, SpeedKmh, IsMocked);
    }
}

internal sealed class PositionValidator : AbstractValidator<PositionInput>
{
    public PositionValidator()
    {
        RuleFor(p => p.Latitude).InclusiveBetween(-90, 90);
        RuleFor(p => p.Longitude).InclusiveBetween(-180, 180);
        RuleFor(p => p.AccuracyMeters).InclusiveBetween(0, 100_000);
        RuleFor(p => p.SpeedKmh).InclusiveBetween(0, 1000);
    }
}

internal static class Live
{
    public static LivePosition Of(Trip t, string state) => new(
        t.RepId, t.RepName, t.TeamId, t.Id, t.LastLatitude ?? 0, t.LastLongitude ?? 0, t.LastSpeedKmh,
        t.LastPointAtUtc ?? t.StartedAtUtc, Math.Round(t.DistanceMeters / 1000, 2), state);
}

// ---------------------------------------------------------------------------

public sealed record StartTripCommand(PositionInput? Position) : ICommand<Guid>;

internal sealed class StartTripHandler(IFieldDbContext db, FieldAccess access, IPlanDirectory plans, IFieldRealtime realtime, TimeProvider time)
    : ICommandHandler<StartTripCommand, Guid>
{
    public async Task<Result<Guid>> Handle(StartTripCommand command, CancellationToken cancellationToken)
    {
        var me = access.Me();
        if (me.IsFailure)
        {
            return me.Error;
        }

        // رحلة مفتوحة أو إغلاقها بانتظار المشرف: لا رحلة جديدة حتى تُحسم
        if (await db.Trips.AnyAsync(t => t.RepId == me.Value.Id && t.Status != TripStatus.Closed, cancellationToken))
        {
            return FieldErrors.TripAlreadyOpen;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var today = BusinessClock.Today(time);
        var planned = await plans.GetDayStopsAsync(me.Value.Id, today, cancellationToken);
        var trip = Trip.Start(me.Value, today, now, planned.Count);

        if (command.Position is { } p)
        {
            var point = trip.Record(p.ToSample(now));
            if (point.IsSuccess)
            {
                db.GpsPoints.Add(point.Value.Point);
            }
        }

        db.Trips.Add(trip);
        await db.SaveChangesAsync(cancellationToken);

        await realtime.ActivityAsync(AlertMapping.Address(trip), new FieldActivity(trip.RepId, trip.RepName, "TripStarted", null, null, now), cancellationToken);
        if (trip.LastLatitude.HasValue)
        {
            await realtime.PositionAsync(AlertMapping.Address(trip), Live.Of(trip, "Stopped"), cancellationToken);
        }

        return trip.Id;
    }
}

/// <summary>دفعة نقاط تتبع من الجهاز (يرسلها كل دقيقة أو عند عودة الاتصال، لا نقطة لكل طلب).</summary>
public sealed record RecordPointsCommand(IReadOnlyList<PositionInput> Points) : ICommand<int>;

internal sealed class RecordPointsValidator : AbstractValidator<RecordPointsCommand>
{
    public RecordPointsValidator()
    {
        RuleFor(c => c.Points).NotEmpty().Must(p => p.Count <= 500).WithMessage("حتى 500 نقطة في الدفعة.");
        RuleForEach(c => c.Points).SetValidator(new PositionValidator());
    }
}

internal sealed class RecordPointsHandler(
    IFieldDbContext db, FieldAccess access, IPlanDirectory plans, IFieldRealtime realtime, TrackingMonitor monitor, TimeProvider time)
    : ICommandHandler<RecordPointsCommand, int>
{
    public async Task<Result<int>> Handle(RecordPointsCommand command, CancellationToken cancellationToken)
    {
        var me = access.Me();
        if (me.IsFailure)
        {
            return me.Error;
        }

        var trip = await db.Trips.FirstOrDefaultAsync(t => t.RepId == me.Value.Id && t.Status == TripStatus.Open, cancellationToken);
        if (trip is null)
        {
            return FieldErrors.NoOpenTrip;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var suspicious = 0;
        var mocked = false;
        foreach (var p in command.Points.OrderBy(p => p.RecordedAtUtc ?? now))
        {
            var outcome = trip.Record(p.ToSample(now));
            if (outcome.IsFailure)
            {
                continue;
            }

            db.GpsPoints.Add(outcome.Value.Point);
            suspicious += outcome.Value.Suspicious ? 1 : 0;
            mocked |= p.IsMocked;
        }

        // موقع محاكى أو قفزة مستحيلة: تنبيه حرج واحد للدفعة (مكافحة التلاعب الميداني)
        if (suspicious > 0)
        {
            var alert = FieldAlert.Raise(me.Value, mocked ? AlertType.MockLocation : AlertType.ImplausibleSpeed, AlertSeverity.Critical,
                mocked ? "الجهاز يرسل موقعاً محاكى (Mock location)." : $"{suspicious} نقطة بقفزات سرعة مستحيلة: موقع مزيف أو خطأ في الجهاز.",
                now, trip.Id, latitude: trip.LastLatitude, longitude: trip.LastLongitude);
            db.Alerts.Add(alert);
            await db.SaveChangesAsync(cancellationToken);
            await realtime.AlertAsync(AlertMapping.Address(trip), AlertMapping.ToResponse(alert), cancellationToken);
        }
        else
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        var inVisit = await db.Visits.AnyAsync(v => v.TripId == trip.Id && v.Status == VisitStatus.Open, cancellationToken);
        await realtime.PositionAsync(AlertMapping.Address(trip), Live.Of(trip, TrackingMonitor.StateOf(trip, inVisit, now)), cancellationToken);

        var plan = await plans.GetDayStopsAsync(trip.RepId, trip.Date, cancellationToken);
        await monitor.EvaluateAsync(trip, plan, now, cancellationToken);
        return command.Points.Count;
    }
}

// ---------------------------------------------------------------------------

public sealed record CheckInCommand(Guid CustomerId, PositionInput Position, string? ExceptionReason) : ICommand<Guid>;

internal sealed class CheckInValidator : AbstractValidator<CheckInCommand>
{
    public CheckInValidator()
    {
        RuleFor(c => c.CustomerId).NotEmpty();
        RuleFor(c => c.Position).NotNull().SetValidator(new PositionValidator());
        RuleFor(c => c.ExceptionReason).MaximumLength(300);
    }
}

internal sealed class CheckInHandler(
    IFieldDbContext db, FieldAccess access, ICustomerDirectory customers, IPlanDirectory plans, IPolicyProvider policies, IFieldRealtime realtime, TimeProvider time)
    : ICommandHandler<CheckInCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CheckInCommand command, CancellationToken cancellationToken)
    {
        var me = access.Me();
        if (me.IsFailure)
        {
            return me.Error;
        }

        // BR-10: لا زيارة خارج رحلة مفتوحة، ولا زيارتان مفتوحتان معاً
        var trip = await db.Trips.FirstOrDefaultAsync(t => t.RepId == me.Value.Id && t.Status == TripStatus.Open, cancellationToken);
        if (trip is null)
        {
            return FieldErrors.NoOpenTrip;
        }

        if (await db.Visits.AnyAsync(v => v.TripId == trip.Id && v.Status == VisitStatus.Open, cancellationToken))
        {
            return FieldErrors.OpenVisitExists;
        }

        var found = await customers.GetCustomersAsync([command.CustomerId], cancellationToken);
        var customer = found.Count > 0 ? found[0] : null;
        if (customer is null || customer.CurrentRepId != me.Value.Id || !customer.IsActive)
        {
            return FieldErrors.CustomerNotAssigned;
        }

        if (customer.Latitude is not { } clat || customer.Longitude is not { } clng)
        {
            return FieldErrors.CustomerHasNoLocation;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var geofence = customer.GeofenceMeters ?? await policies.GetIntAsync(PolicyKeys.VisitGeofenceMeters, 150, cancellationToken);
        var plan = await plans.GetDayStopsAsync(me.Value.Id, trip.Date, cancellationToken);
        var stop = plan.FirstOrDefault(s => s.CustomerId == customer.Id);

        var sample = command.Position.ToSample(now);
        var created = Visit.CheckIn(trip, new VisitCustomer(customer.Id, customer.Code, customer.Name, (double)clat, (double)clng, geofence),
            sample, stop is not null, stop?.Sequence, command.ExceptionReason);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var visit = created.Value;
        var point = trip.Record(sample);
        if (point.IsSuccess)
        {
            db.GpsPoints.Add(point.Value.Point);
        }

        trip.VisitRecorded();
        db.Visits.Add(visit);

        // BR-11: الزيارة خارج النطاق أو بموقع محاكى تُعلَّم استثناءً يصل للمشرف فوراً
        var alerts = new List<FieldAlert>();
        if (!visit.WithinGeofence)
        {
            alerts.Add(FieldAlert.Raise(me.Value, AlertType.OutsideGeofence, AlertSeverity.Warning,
                $"زيارة «{customer.Name}» على بعد {visit.DistanceMeters:0} م (النطاق {geofence} م). السبب: {visit.ExceptionReason}",
                now, trip.Id, visit.Id, customer.Id, sample.Latitude, sample.Longitude));
        }

        if (visit.IsMockedLocation)
        {
            alerts.Add(FieldAlert.Raise(me.Value, AlertType.MockLocation, AlertSeverity.Critical,
                $"وصول إلى «{customer.Name}» بموقع محاكى. السبب المذكور: {visit.ExceptionReason}", now, trip.Id, visit.Id, customer.Id, sample.Latitude, sample.Longitude));
        }

        if (stop is null && plan.Count > 0)
        {
            alerts.Add(FieldAlert.Raise(me.Value, AlertType.UnplannedVisit, AlertSeverity.Info,
                $"زيارة غير مخططة لـ«{customer.Name}».", now, trip.Id, visit.Id, customer.Id));
        }

        db.Alerts.AddRange(alerts);
        await db.SaveChangesAsync(cancellationToken);

        var address = AlertMapping.Address(trip);
        await realtime.ActivityAsync(address, new FieldActivity(trip.RepId, trip.RepName, "CheckIn", customer.Name, visit.WithinGeofence, now), cancellationToken);
        await realtime.PositionAsync(address, Live.Of(trip, "InVisit"), cancellationToken);
        foreach (var a in alerts)
        {
            await realtime.AlertAsync(address, AlertMapping.ToResponse(a), cancellationToken);
        }

        return visit.Id;
    }
}

public sealed record CheckOutCommand(Guid VisitId, VisitOutcome Outcome, string? Notes) : ICommand;

internal sealed class CheckOutValidator : AbstractValidator<CheckOutCommand>
{
    public CheckOutValidator()
    {
        RuleFor(c => c.Outcome).IsInEnum();
        RuleFor(c => c.Notes).MaximumLength(500);
    }
}

internal sealed class CheckOutHandler(IFieldDbContext db, FieldAccess access, IFieldRealtime realtime, TimeProvider time) : ICommandHandler<CheckOutCommand>
{
    public async Task<Result> Handle(CheckOutCommand command, CancellationToken cancellationToken)
    {
        var me = access.Me();
        if (me.IsFailure)
        {
            return Result.Failure(me.Error);
        }

        var visit = await db.Visits.FirstOrDefaultAsync(v => v.Id == command.VisitId && v.RepId == me.Value.Id, cancellationToken);
        if (visit is null)
        {
            return Result.Failure(FieldErrors.VisitNotFound);
        }

        var now = time.GetUtcNow().UtcDateTime;
        var result = visit.CheckOut(command.Outcome, command.Notes, now);
        if (result.IsFailure)
        {
            return result;
        }

        await db.SaveChangesAsync(cancellationToken);
        var trip = await db.Trips.AsNoTracking().FirstAsync(t => t.Id == visit.TripId, cancellationToken);
        await realtime.ActivityAsync(AlertMapping.Address(trip), new FieldActivity(trip.RepId, trip.RepName, "CheckOut", visit.CustomerName, null, now), cancellationToken);
        await realtime.PositionAsync(AlertMapping.Address(trip), Live.Of(trip, "Stopped"), cancellationToken);
        return Result.Success();
    }
}

public sealed record CloseTripCommand(PositionInput? Position) : ICommand;

/// <summary>
/// إقفال الرحلة يمر دائماً بالإغلاق اليومي (UC-19). هذا المسار المختصر يكفي يوماً بلا نقد (متوقع = صفر)،
/// ومن حصّل نقداً يستخدم شاشة الإغلاق اليومي ليدخل النقد الفعلي فيُطابَق بالمتوقع.
/// </summary>
internal sealed class CloseTripHandler(Finance.ClosingService closing) : ICommandHandler<CloseTripCommand>
{
    public async Task<Result> Handle(CloseTripCommand command, CancellationToken cancellationToken)
    {
        var result = await closing.CloseAsync(null, null, null, command.Position, cancellationToken);
        return result.IsSuccess ? Result.Success() : Result.Failure(result.Error);
    }
}

public sealed record AcknowledgeAlertCommand(Guid Id) : ICommand;

internal sealed class AcknowledgeAlertHandler(IFieldDbContext db, FieldAccess access, TimeProvider time) : ICommandHandler<AcknowledgeAlertCommand>
{
    public async Task<Result> Handle(AcknowledgeAlertCommand command, CancellationToken cancellationToken)
    {
        var alert = await db.Alerts.FirstOrDefaultAsync(a => a.Id == command.Id, cancellationToken);
        if (alert is null)
        {
            return Result.Failure(FieldErrors.AlertNotFound);
        }

        var viewer = access.Viewer;
        alert.Acknowledge(viewer.Id, viewer.Name, time.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
