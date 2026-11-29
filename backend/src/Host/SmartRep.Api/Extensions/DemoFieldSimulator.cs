using Microsoft.EntityFrameworkCore;
using SmartRep.Customers.Domain.Customers;
using SmartRep.Customers.Infrastructure.Persistence;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Domain;
using SmartRep.Field.Domain.Alerts;
using SmartRep.Field.Domain.Trips;
using SmartRep.Field.Domain.Visits;
using SmartRep.Field.Infrastructure.Persistence;
using SmartRep.Planning.Domain.RoutePlans;
using SmartRep.Planning.Infrastructure.Persistence;

namespace SmartRep.Api.Extensions;

/// <summary>
/// محاكاة ميدانية لبيئة التطوير والعرض فقط (Demo:SimulateField): تحرّك المناديب التجريبيين بين عملائهم
/// الحقيقيين على الخريطة، فتُرى خريطة الفريق اللحظية حية دون هواتف فعلية.
///
/// المحاكاة لا تتجاوز قواعد النظام: تستخدم نفس كيانات النطاق (الرحلة، الزيارة، التحقق الجغرافي)،
/// وتدفع نفس الأحداث اللحظية. الزمن مضغوط (كل نبضة ≈ دقيقة ميدانية) ليظهر التقدم بسرعة.
/// لا تُسجَّل هذه الخدمة إطلاقاً خارج بيئة التطوير.
/// </summary>
internal sealed partial class DemoFieldSimulator(IServiceScopeFactory scopes, ILogger<DemoFieldSimulator> logger, TimeProvider time, IConfiguration configuration) : BackgroundService
{
    private const double StepMeters = 140;
    private static readonly GeoPoint Depot = new(15.3547, 44.2066); // المركز الرئيسي — وسط صنعاء
    private readonly Dictionary<Guid, RepState> _reps = [];

    private sealed class RepState
    {
        public required string Name { get; init; }

        public required List<(Guid Id, string Code, string Name, GeoPoint At, int Geofence)> Route { get; init; }

        public required Guid CompanyId { get; init; }

        public required Guid BranchId { get; init; }

        public Guid? TeamId { get; init; }

        public GeoPoint Position { get; set; } = Depot;

        public int Target { get; set; }

        public int VisitTicksLeft { get; set; }

        public Guid? OpenVisitId { get; set; }

        public DateOnly Day { get; set; }

        public bool Done { get; set; }

        /// <summary>نبضات الانتظار قبل جولة جديدة (وضع العرض المستمر).</summary>
        public int RestTicks { get; set; }

        /// <summary>ترتيب المندوب في المحاكاة (لتوزيع الاستثناءات على بعضهم).</summary>
        public int Index { get; init; }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(8), stoppingToken);
        LogStarted(logger);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(6));
        do
        {
            try
            {
                await TickAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogTickFailed(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task TickAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var field = scope.ServiceProvider.GetRequiredService<FieldDbContext>();
        var realtime = scope.ServiceProvider.GetRequiredService<IFieldRealtime>();
        var now = time.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now.AddHours(3));

        if (_reps.Count == 0 || _reps.Values.Any(r => r.Day != today))
        {
            await PrepareDayAsync(scope.ServiceProvider, today, now, ct);
        }

        // وضع العرض المستمر: من أنهى جولته يستريح قليلاً ثم يبدأ جولة جديدة، فتبقى الخريطة حية
        foreach (var rep in _reps.Values.Where(r => r.Done && configuration.GetValue<bool>("Demo:LoopRounds")))
        {
            if (++rep.RestTicks >= 20)
            {
                rep.Done = false;
                rep.RestTicks = 0;
                rep.Target = 0;
            }
        }

        foreach (var (repId, rep) in _reps.Where(r => !r.Value.Done))
        {
            var trip = await field.Trips.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.RepId == repId && t.Status == TripStatus.Open, ct);
            var refRep = new RepRef(repId, rep.Name, rep.CompanyId, rep.BranchId, rep.TeamId);
            var address = new TeamAddress(rep.CompanyId, rep.BranchId, rep.TeamId);

            if (trip is null)
            {
                trip = Trip.Start(refRep, today, now, rep.Route.Count);
                field.Trips.Add(trip);
                await realtime.ActivityAsync(address, new FieldActivity(repId, rep.Name, "TripStarted", null, null, now), ct);
            }

            if (rep.OpenVisitId is { } visitId)
            {
                // داخل زيارة: ينتظر حتى تنتهي مدتها ثم ينصرف
                if (--rep.VisitTicksLeft <= 0)
                {
                    var visit = await field.Visits.IgnoreQueryFilters().FirstAsync(v => v.Id == visitId, ct);
                    var outcome = (VisitOutcome)(Math.Abs(visit.CustomerCode.GetHashCode(StringComparison.Ordinal)) % 3);
                    visit.CheckOut(outcome, null, now);
                    rep.OpenVisitId = null;
                    rep.Target++;
                    await field.SaveChangesAsync(ct);
                    await realtime.ActivityAsync(address, new FieldActivity(repId, rep.Name, "CheckOut", visit.CustomerName, null, now), ct);
                }

                continue;
            }

            if (rep.Target >= rep.Route.Count)
            {
                // أنهى عملاءه: يعود للمركز ثم يُقفل الرحلة
                if (Geo.DistanceMeters(rep.Position, Depot) > StepMeters)
                {
                    await MoveAsync(field, realtime, trip, rep, Depot, now, ct);
                }
                else
                {
                    trip.Close(now, hasOpenVisit: false);
                    rep.Done = true;
                    await field.SaveChangesAsync(ct);
                    await realtime.ActivityAsync(address, new FieldActivity(repId, rep.Name, "TripClosed", null, null, now), ct);
                    await realtime.PositionAsync(address, Live(trip, "Finished"), ct);
                }

                continue;
            }

            var stop = rep.Route[rep.Target];
            if (Geo.DistanceMeters(rep.Position, stop.At) > 60)
            {
                await MoveAsync(field, realtime, trip, rep, stop.At, now, ct);
                continue;
            }

            // وصل: زيارة واحدة من كل سبع تقريباً خارج النطاق بسبب، لتظهر الاستثناءات كما في الواقع
            var outside = rep.Index % 2 == 0 && rep.Target == 1;
            var at = outside ? Offset(stop.At, 320) : Offset(stop.At, 25);
            var sample = new GpsSample(now, at.Latitude, at.Longitude, 12, 0, false);
            var created = Visit.CheckIn(trip, new VisitCustomer(stop.Id, stop.Code, stop.Name, stop.At.Latitude, stop.At.Longitude, stop.Geofence),
                sample, planned: true, rep.Target + 1, outside ? "المحل داخل سوق مغلق، الدخول من البوابة الخلفية" : null);
            if (created.IsFailure)
            {
                rep.Target++;
                continue;
            }

            field.Visits.Add(created.Value);
            trip.VisitRecorded();
            rep.OpenVisitId = created.Value.Id;
            rep.VisitTicksLeft = 5 + (rep.Target % 4);

            FieldAlert? alert = null;
            if (outside)
            {
                alert = FieldAlert.Raise(refRep, AlertType.OutsideGeofence, AlertSeverity.Warning,
                    $"زيارة «{stop.Name}» على بعد {created.Value.DistanceMeters:0} م (النطاق {stop.Geofence} م). السبب: {created.Value.ExceptionReason}",
                    now, trip.Id, created.Value.Id, stop.Id, at.Latitude, at.Longitude);
                field.Alerts.Add(alert);
            }

            await field.SaveChangesAsync(ct);
            await realtime.ActivityAsync(address, new FieldActivity(repId, rep.Name, "CheckIn", stop.Name, !outside, now), ct);
            await realtime.PositionAsync(address, Live(trip, "InVisit"), ct);
            if (alert is not null)
            {
                await realtime.AlertAsync(address, new AlertResponse(alert.Id, alert.Type.ToString(), alert.Severity.ToString(), alert.Message,
                    alert.RepId, alert.RepName, alert.TripId, alert.CustomerId, alert.Latitude, alert.Longitude, alert.OccurredAtUtc, false, null), ct);
            }
        }
    }

    private static async Task MoveAsync(FieldDbContext field, IFieldRealtime realtime, Trip trip, RepState rep, GeoPoint target, DateTime now, CancellationToken ct)
    {
        var distance = Geo.DistanceMeters(rep.Position, target);
        var f = Math.Min(1, StepMeters / Math.Max(distance, 1));
        rep.Position = new GeoPoint(
            rep.Position.Latitude + ((target.Latitude - rep.Position.Latitude) * f),
            rep.Position.Longitude + ((target.Longitude - rep.Position.Longitude) * f));

        var point = trip.Record(new GpsSample(now, rep.Position.Latitude, rep.Position.Longitude, 10, 28 + (rep.Target % 4 * 4), false));
        if (point.IsSuccess)
        {
            field.GpsPoints.Add(point.Value.Point);
        }

        await field.SaveChangesAsync(ct);
        await realtime.PositionAsync(new TeamAddress(trip.CompanyId, trip.BranchId, trip.TeamId), Live(trip, "Moving"), ct);
    }

    /// <summary>بداية يوم المحاكاة: مسار كل مندوب = عملاؤه بترتيب أقرب جار، مع خطة يومية منشورة إن لم توجد.</summary>
    private async Task PrepareDayAsync(IServiceProvider services, DateOnly today, DateTime now, CancellationToken ct)
    {
        var crm = services.GetRequiredService<CustomersDbContext>();
        var planning = services.GetRequiredService<PlanningDbContext>();
        var field = services.GetRequiredService<FieldDbContext>();

        var customers = await crm.Customers.IgnoreQueryFilters()
            .Where(c => c.CurrentRepId != null && c.Status == CustomerStatus.Active && c.Latitude != null)
            .ToListAsync(ct);

        // مندوب يُترك للتجربة اليدوية من «رحلتي اليوم» (لا تحرّكه المحاكاة)
        var manual = configuration["Demo:ManualRep"];

        _reps.Clear();
        foreach (var group in customers.GroupBy(c => c.CurrentRepId!.Value))
        {
            var first = group.First();
            if (!string.IsNullOrEmpty(manual) && first.CurrentRepName == manual)
            {
                continue;
            }

            var pending = group.Select(c => (c.Id, c.Code, c.Name, At: new GeoPoint((double)c.Latitude!, (double)c.Longitude!), Geofence: c.GeofenceMeters ?? 150)).ToList();
            var route = new List<(Guid, string, string, GeoPoint, int)>();
            var cursor = Depot;
            while (pending.Count > 0)
            {
                var next = pending.MinBy(p => Geo.DistanceMeters(cursor, p.At));
                pending.Remove(next);
                route.Add(next);
                cursor = next.At;
            }

            // من أنهى رحلة اليوم سابقاً لا يُعاد تشغيله (إلا في وضع العرض المستمر)
            var finishedToday = !configuration.GetValue<bool>("Demo:LoopRounds")
                && await field.Trips.IgnoreQueryFilters().AnyAsync(t => t.RepId == group.Key && t.Date == today && t.Status == TripStatus.Closed, ct);
            var state = new RepState
            {
                Name = first.CurrentRepName ?? "مندوب",
                Route = route,
                CompanyId = first.CompanyId,
                BranchId = first.BranchId,
                TeamId = first.CurrentTeamId,
                Day = today,
                Done = finishedToday,
                Index = _reps.Count,
            };

            // استئناف من آخر موقع إن كانت هناك رحلة مفتوحة، وتخطي من زارهم اليوم
            var open = await field.Trips.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.RepId == group.Key && t.Status == TripStatus.Open, ct);
            if (open is { LastLatitude: { } lat, LastLongitude: { } lng })
            {
                state.Position = new GeoPoint(lat, lng);
                var visited = await field.Visits.IgnoreQueryFilters().Where(v => v.TripId == open.Id).ToListAsync(ct);
                state.Target = route.FindIndex(r => visited.All(v => v.CustomerId != r.Item1));
                if (state.Target < 0)
                {
                    state.Target = route.Count;
                }

                var openVisit = visited.FirstOrDefault(v => v.Status == VisitStatus.Open);
                state.OpenVisitId = openVisit?.Id;
                state.VisitTicksLeft = 1;
            }

            _reps[group.Key] = state;
            await EnsureDayPlanAsync(planning, group.Key, state, today, now, ct);
        }
    }

    private static async Task EnsureDayPlanAsync(PlanningDbContext planning, Guid repId, RepState rep, DateOnly today, DateTime now, CancellationToken ct)
    {
        var covered = await planning.RoutePlans.IgnoreQueryFilters()
            .AnyAsync(p => p.RepId == repId && p.Status != PlanStatus.Returned && p.StartDate <= today && p.EndDate >= today, ct);
        if (covered)
        {
            return;
        }

        var plan = RoutePlan.Create(rep.CompanyId, rep.BranchId, repId, rep.Name, rep.TeamId, $"خطة يوم {today:yyyy-MM-dd} — {rep.Name}",
            PlanPeriod.Daily, today, new Person(Guid.Empty, "المحاكاة الميدانية"));
        plan.SetStops(rep.Route.Select((r, i) => new StopInput(today, i + 1, r.Id, r.Code, r.Name, VisitPurpose.Sales,
            new TimeOnly(8 + (i * 2 % 10), 0), null, (decimal)r.At.Latitude, (decimal)r.At.Longitude)).ToList(), 80);
        plan.Submit(requiresApproval: false, now);
        planning.RoutePlans.Add(plan);
        await planning.SaveChangesAsync(ct);
    }

    private static GeoPoint Offset(GeoPoint p, double meters) => new(p.Latitude + (meters / 111_320), p.Longitude);

    private static LivePosition Live(Trip t, string state) => new(
        t.RepId, t.RepName, t.TeamId, t.Id, t.LastLatitude ?? 0, t.LastLongitude ?? 0, t.LastSpeedKmh,
        t.LastPointAtUtc ?? t.StartedAtUtc, Math.Round(t.DistanceMeters / 1000, 2), state);

    [LoggerMessage(Level = LogLevel.Information, Message = "Demo field simulator started (development only).")]
    private static partial void LogStarted(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Demo field simulator tick failed")]
    private static partial void LogTickFailed(ILogger logger, Exception exception);
}
