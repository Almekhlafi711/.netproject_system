using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.Planning.Application.RoutePlans;
using SmartRep.Planning.Application.Targets;
using SmartRep.Planning.Domain.RoutePlans;
using SmartRep.Planning.Domain.Targets;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Planning.Presentation;

public sealed record PlanListRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null, PlanStatus? Status = null, Guid? RepId = null);

public sealed record SetStopsRequest(IReadOnlyList<StopRequest> Stops);

public sealed record ReviewRequest(bool Approve, string? Note);

public sealed record SaveTargetRequest(Guid RepId, DateOnly Month, IReadOnlyList<MixInput> Mix, string? Notes);

public sealed record CopyTargetsRequest(DateOnly Month, decimal GrowthPercent);

/// <summary>نقاط API وحدة التخطيط تحت <c>/api/v1/planning</c>.</summary>
public static class PlanningEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var planning = api.MapGroup("planning");
        MapPlans(planning.MapGroup("plans").WithTags("Planning - Route plans"));
        MapTargets(planning.MapGroup("targets").WithTags("Planning - Targets"));

        planning.MapGet("overview", async (DateOnly? today, IQueryHandler<GetPlanningOverviewQuery, PlanningOverview> h, TimeProvider time, CancellationToken ct) =>
                (await h.Handle(new GetPlanningOverviewQuery(today ?? DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime)), ct)).ToOk())
            .RequirePermission(Permissions.Planning.Read)
            .WithTags("Planning")
            .WithSummary("تغطية المناديب بخطط الأسبوع الحالي وما ينتظر الاعتماد");

        planning.MapGet("day", async (Guid? repId, DateOnly? date, IQueryHandler<GetDayRouteQuery, DayRoute> h, TimeProvider time, CancellationToken ct) =>
                (await h.Handle(new GetDayRouteQuery(repId, date ?? DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime)), ct)).ToOk())
            .RequirePermission(Permissions.Planning.Read)
            .WithTags("Planning")
            .WithSummary("مسار يوم المندوب من خطته المنشورة");

        planning.MapGet("reps/{repId:guid}/customers", async (Guid repId, IQueryHandler<GetRepCustomersQuery, IReadOnlyList<DirectoryCustomer>> h, CancellationToken ct) =>
                (await h.Handle(new GetRepCustomersQuery(repId), ct)).ToOk())
            .RequirePermission(Permissions.Planning.Manage)
            .WithTags("Planning")
            .WithSummary("عملاء المندوب النشطون لإضافتهم إلى خطته");
    }

    private static void MapPlans(RouteGroupBuilder plans)
    {
        plans.MapGet("", async ([AsParameters] PlanListRequest r, IQueryHandler<GetPlansQuery, PagedResult<PlanSummary>> h, CancellationToken ct) =>
                (await h.Handle(new GetPlansQuery(new PageRequest(r.Page, r.PageSize, r.Search), r.Status, r.RepId), ct)).ToOk())
            .RequirePermission(Permissions.Planning.Read)
            .WithSummary("خطط السير ضمن نطاقك");

        plans.MapGet("{id:guid}", async (Guid id, IQueryHandler<GetPlanQuery, PlanDetail> h, CancellationToken ct) =>
                (await h.Handle(new GetPlanQuery(id), ct)).ToOk())
            .RequirePermission(Permissions.Planning.Read)
            .WithSummary("خطة بزياراتها مرتبة حسب اليوم");

        plans.MapPost("", async (CreatePlanCommand c, ICommandHandler<CreatePlanCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToCreated(id => $"/api/v1/planning/plans/{id}"))
            .RequirePermission(Permissions.Planning.Manage)
            .WithSummary("إنشاء خطة سير (يومية/أسبوعية/شهرية) لمندوب")
            .ProducesValidationProblem();

        plans.MapPut("{id:guid}/stops", async (Guid id, SetStopsRequest r, ICommandHandler<SetStopsCommand> h, CancellationToken ct) =>
                (await h.Handle(new SetStopsCommand(id, r.Stops), ct)).ToNoContent())
            .RequirePermission(Permissions.Planning.Manage)
            .WithSummary("حفظ زيارات الخطة وترتيبها (عملاء المندوب فقط)");

        plans.MapPost("{id:guid}/submit", async (Guid id, ICommandHandler<SubmitPlanCommand, PlanStatus> h, CancellationToken ct) =>
                (await h.Handle(new SubmitPlanCommand(id), ct)).ToOk())
            .RequirePermission(Permissions.Planning.Manage)
            .WithSummary("رفع الخطة: للاعتماد إن اشترطته السياسة، وإلا تُنشر مباشرة");

        plans.MapPost("{id:guid}/review", async (Guid id, ReviewRequest r, ICommandHandler<ReviewPlanCommand> h, CancellationToken ct) =>
                (await h.Handle(new ReviewPlanCommand(id, r.Approve, r.Note), ct)).ToNoContent())
            .RequirePermission(Permissions.Planning.Approve)
            .WithSummary("اعتماد الخطة ونشرها أو إعادتها للتعديل (BR-02)");

        plans.MapPost("{id:guid}/copy", async (Guid id, ICommandHandler<CopyPlanCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(new CopyPlanCommand(id), ct)).ToOk())
            .RequirePermission(Permissions.Planning.Manage)
            .WithSummary("نسخ الخطة للفترة التالية كمسودة");
    }

    private static void MapTargets(RouteGroupBuilder targets)
    {
        targets.MapGet("", async (DateOnly? month, IQueryHandler<GetTargetsQuery, IReadOnlyList<TargetResponse>> h, TimeProvider time, CancellationToken ct) =>
                (await h.Handle(new GetTargetsQuery(month ?? DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime)), ct)).ToOk())
            .RequirePermission(Permissions.Planning.Read)
            .WithSummary("أهداف المناديب لشهر");

        targets.MapPut("", async (SaveTargetRequest r, ICommandHandler<SaveTargetCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(new SaveTargetCommand(r.RepId, r.Month, r.Mix, r.Notes), ct)).ToOk())
            .RequirePermission(Permissions.Planning.TargetsManage)
            .WithSummary("إنشاء هدف المندوب للشهر أو تعديل مسودته (بمزيج المنتجات)");

        targets.MapPost("{id:guid}/approve", async (Guid id, ICommandHandler<ApproveTargetCommand> h, CancellationToken ct) =>
                (await h.Handle(new ApproveTargetCommand(id), ct)).ToNoContent())
            .RequirePermission(Permissions.Planning.Approve)
            .WithSummary("اعتماد الهدف (BR-02: ليس من وضعه)");

        targets.MapPost("copy", async (CopyTargetsRequest r, ICommandHandler<CopyTargetsCommand, int> h, CancellationToken ct) =>
                (await h.Handle(new CopyTargetsCommand(r.Month, r.GrowthPercent), ct)).ToOk())
            .RequirePermission(Permissions.Planning.TargetsManage)
            .WithSummary("نسخ أهداف الشهر السابق بنسبة نمو كمسودات");
    }
}
