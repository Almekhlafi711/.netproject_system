using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Field.Application;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Domain.Alerts;
using SmartRep.Field.Domain.Visits;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Field.Presentation;

public sealed record PositionRequest(PositionInput? Position);

public sealed record PointsRequest(IReadOnlyList<PositionInput> Points);

public sealed record CheckInRequest(Guid CustomerId, PositionInput Position, string? ExceptionReason);

public sealed record CheckOutRequest(VisitOutcome Outcome, string? Notes);

public sealed record TripListRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null, Guid? RepId = null, DateOnly? From = null, DateOnly? To = null);

public sealed record VisitListRequest(
    int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null, Guid? RepId = null, Guid? CustomerId = null,
    bool ExceptionsOnly = false, DateOnly? From = null, DateOnly? To = null);

public sealed record AlertListRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize, bool? Unacknowledged = null, AlertType? Type = null);

/// <summary>نقاط API وحدة الميدان تحت <c>/api/v1/field</c>: أوامر المندوب، ولوحات المشرف.</summary>
public static class FieldEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var field = api.MapGroup("field");
        MapRep(field.MapGroup("me").WithTags("Field - Rep"));
        MapSupervision(field);
    }

    /// <summary>أوامر المندوب في الميدان (من تطبيقه أو المتصفح).</summary>
    private static void MapRep(RouteGroupBuilder me)
    {
        me.MapGet("day", async (IQueryHandler<GetMyFieldDayQuery, MyFieldDay> h, CancellationToken ct) =>
                (await h.Handle(new GetMyFieldDayQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Field.Execute)
            .WithSummary("يوم المندوب: الرحلة، خطة اليوم بحالة كل عميل، والزيارة المفتوحة");

        me.MapPost("trip/start", async (PositionRequest r, ICommandHandler<StartTripCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(new StartTripCommand(r.Position), ct)).ToOk())
            .RequirePermission(Permissions.Field.Execute)
            .WithSummary("بدء رحلة اليوم (FR-17)");

        me.MapPost("trip/points", async (PointsRequest r, ICommandHandler<RecordPointsCommand, int> h, CancellationToken ct) =>
                (await h.Handle(new RecordPointsCommand(r.Points), ct)).ToOk())
            .RequirePermission(Permissions.Field.Execute)
            .WithSummary("دفعة نقاط تتبع (FR-18)");

        me.MapPost("trip/close", async (PositionRequest r, ICommandHandler<CloseTripCommand> h, CancellationToken ct) =>
                (await h.Handle(new CloseTripCommand(r.Position), ct)).ToNoContent())
            .RequirePermission(Permissions.Field.Execute)
            .WithSummary("إقفال الرحلة (BR-10: بعد إغلاق كل الزيارات)");

        me.MapPost("visits", async (CheckInRequest r, ICommandHandler<CheckInCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(new CheckInCommand(r.CustomerId, r.Position, r.ExceptionReason), ct)).ToOk())
            .RequirePermission(Permissions.Field.Execute)
            .WithSummary("تسجيل الوصول للعميل مع التحقق الجغرافي (FR-19، BR-11)");

        me.MapPost("visits/{id:guid}/checkout", async (Guid id, CheckOutRequest r, ICommandHandler<CheckOutCommand> h, CancellationToken ct) =>
                (await h.Handle(new CheckOutCommand(id, r.Outcome, r.Notes), ct)).ToNoContent())
            .RequirePermission(Permissions.Field.Execute)
            .WithSummary("تسجيل الانصراف ونتيجة الزيارة");
    }

    /// <summary>متابعة الفريق: الخريطة اللحظية، الرحلات، الزيارات، التنبيهات.</summary>
    private static void MapSupervision(RouteGroupBuilder field)
    {
        field.MapGet("live", async (DateOnly? date, IQueryHandler<GetTeamLiveQuery, TeamLive> h, CancellationToken ct) =>
                (await h.Handle(new GetTeamLiveQuery(date), ct)).ToOk())
            .RequirePermission(Permissions.Field.TrackingRead)
            .WithTags("Field - Tracking")
            .WithSummary("خريطة الفريق: موقع وحالة كل مندوب والتزامه بالخطة (FR-22)");

        var trips = field.MapGroup("trips").WithTags("Field - Trips");
        trips.MapGet("", async ([AsParameters] TripListRequest r, IQueryHandler<GetTripsQuery, PagedResult<TripSummary>> h, CancellationToken ct) =>
                (await h.Handle(new GetTripsQuery(new PageRequest(r.Page, r.PageSize, r.Search), r.RepId, r.From, r.To), ct)).ToOk())
            .RequireAnyPermission(Permissions.Field.TrackingRead, Permissions.Field.Execute)
            .WithSummary("سجل الرحلات بمسافاتها وزياراتها والتزامها بالخطة");

        trips.MapGet("{id:guid}", async (Guid id, IQueryHandler<GetTripQuery, TripDetail> h, CancellationToken ct) =>
                (await h.Handle(new GetTripQuery(id), ct)).ToOk())
            .RequireAnyPermission(Permissions.Field.TrackingRead, Permissions.Field.Execute)
            .WithSummary("تفاصيل الرحلة: المسار والزيارات والخطة والتنبيهات (لإعادة تشغيل اليوم)");

        var visits = field.MapGroup("visits").WithTags("Field - Visits");
        visits.MapGet("", async ([AsParameters] VisitListRequest r, IQueryHandler<GetVisitsQuery, PagedResult<VisitResponse>> h, CancellationToken ct) =>
                (await h.Handle(new GetVisitsQuery(new PageRequest(r.Page, r.PageSize, r.Search), r.RepId, r.CustomerId, r.ExceptionsOnly, r.From, r.To), ct)).ToOk())
            .RequireAnyPermission(Permissions.Field.TrackingRead, Permissions.Field.Execute, Permissions.Customers.Read)
            .WithSummary("الزيارات مع نتيجة التحقق الجغرافي");

        visits.MapGet("stats", async (Guid? repId, DateOnly? from, DateOnly? to, IQueryHandler<GetVisitStatsQuery, VisitStats> h, CancellationToken ct) =>
                (await h.Handle(new GetVisitStatsQuery(repId, from, to), ct)).ToOk())
            .RequireAnyPermission(Permissions.Field.TrackingRead, Permissions.Field.Execute)
            .WithSummary("مؤشرات الزيارات");

        var alerts = field.MapGroup("alerts").WithTags("Field - Alerts");
        alerts.MapGet("", async ([AsParameters] AlertListRequest r, IQueryHandler<GetAlertsQuery, PagedResult<AlertResponse>> h, CancellationToken ct) =>
                (await h.Handle(new GetAlertsQuery(new PageRequest(r.Page, r.PageSize), r.Unacknowledged, r.Type), ct)).ToOk())
            .RequirePermission(Permissions.Field.TrackingRead)
            .WithSummary("التنبيهات الميدانية: خارج النطاق، تأخر، انحراف، موقع محاكى");

        alerts.MapPost("{id:guid}/acknowledge", async (Guid id, ICommandHandler<AcknowledgeAlertCommand> h, CancellationToken ct) =>
                (await h.Handle(new AcknowledgeAlertCommand(id), ct)).ToNoContent())
            .RequirePermission(Permissions.Field.TrackingRead)
            .WithSummary("تأكيد الاطلاع على التنبيه");
    }
}
