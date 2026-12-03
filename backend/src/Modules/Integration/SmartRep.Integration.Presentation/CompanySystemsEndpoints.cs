using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.Integration.Application.CompanySystems;
using SmartRep.Integration.Application.Outbound;
using SmartRep.Integration.Application.Sync;
using SmartRep.Integration.Domain.Outbound;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Integration.Presentation;

public sealed record SyncRunsRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Feed = null);

public sealed record SyncErrorsRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Feed = null, Guid? RunId = null);

public sealed record RunSyncRequest(string? Feed);

public sealed record SetFeedEnabledRequest(bool IsEnabled);

public sealed record OutboundQueueRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize, OutboundStatus? Status = null);

/// <summary>
/// إدارة التكامل مع أنظمة الشركة (ADR-0004) تحت <c>/api/v1/integration</c>: حالة الاتصال، والمزامنة الواردة، وطابور
/// الإرسال. المتابعة بصلاحية القراءة <c>integration.sync.read</c>، والتشغيل والإيقاف والإعادة بصلاحية إدارة التكامل.
/// </summary>
public static class CompanySystemsEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var integration = api.MapGroup("integration").WithTags("Company systems");
        MapSystems(integration);
        MapSync(integration.MapGroup("sync"));
        MapOutbound(integration.MapGroup("outbound"));
    }

    private static void MapSystems(RouteGroupBuilder integration) =>
        integration.MapGet("systems", async (IQueryHandler<GetCompanySystemsHealthQuery, IReadOnlyList<SystemHealth>> h, CancellationToken ct) =>
                (await h.Handle(new GetCompanySystemsHealthQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Integration.SyncRead)
            .WithSummary("حالة الاتصال بأنظمة الشركة الخمسة: مضبوط، متاح، وزمن الاستجابة");

    private static void MapSync(RouteGroupBuilder sync)
    {
        sync.MapGet("", async (IQueryHandler<GetSyncBoardQuery, IReadOnlyList<SyncFeedStatus>> h, CancellationToken ct) =>
                (await h.Handle(new GetSyncBoardQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Integration.SyncRead)
            .WithSummary("كل مسارات المزامنة بحالتها ونقطة وصولها وآخر نجاح");

        sync.MapGet("runs", async ([AsParameters] SyncRunsRequest r, IQueryHandler<GetSyncRunsQuery, PagedResult<SyncRunView>> h, CancellationToken ct) =>
                (await h.Handle(new GetSyncRunsQuery(new PageRequest(r.Page, r.PageSize), r.Feed), ct)).ToOk())
            .RequirePermission(Permissions.Integration.SyncRead)
            .WithSummary("سجل تشغيلات المزامنة بأعدادها، الأحدث أولاً");

        sync.MapGet("errors", async ([AsParameters] SyncErrorsRequest r, IQueryHandler<GetSyncRecordErrorsQuery, PagedResult<SyncRecordErrorView>> h, CancellationToken ct) =>
                (await h.Handle(new GetSyncRecordErrorsQuery(new PageRequest(r.Page, r.PageSize), r.Feed, r.RunId), ct)).ToOk())
            .RequirePermission(Permissions.Integration.SyncRead)
            .WithSummary("السجلات الواردة التي رُفض تطبيقها وأسبابها (تُعاد تلقائياً في التشغيل التالي)");

        sync.MapPost("run", async (RunSyncRequest r, ICommandHandler<RunSyncNowCommand, SyncQueued> h, CancellationToken ct) =>
            {
                var result = await h.Handle(new RunSyncNowCommand(string.IsNullOrWhiteSpace(r.Feed) ? null : r.Feed), ct);
                return result.IsSuccess ? Results.Accepted(value: result.Value) : result.ToProblem();
            })
            .RequirePermission(Permissions.Integration.Manage)
            .Produces<SyncQueued>(StatusCodes.Status202Accepted)
            .WithSummary("تشغيل فوري في الخلفية لمسار، أو لكل المسارات بالترتيب");

        sync.MapPut("{feed}/enabled", async (string feed, SetFeedEnabledRequest r, ICommandHandler<SetSyncFeedEnabledCommand> h, CancellationToken ct) =>
                (await h.Handle(new SetSyncFeedEnabledCommand(feed, r.IsEnabled), ct)).ToNoContent())
            .RequirePermission(Permissions.Integration.Manage)
            .WithSummary("تفعيل مسار أو إيقافه دون فقد النسخة المحلية أو نقطة المزامنة");

        sync.MapPost("{feed}/reset", async (string feed, ICommandHandler<ResetSyncFeedCommand> h, CancellationToken ct) =>
                (await h.Handle(new ResetSyncFeedCommand(feed), ct)).ToNoContent())
            .RequirePermission(Permissions.Integration.Manage)
            .WithSummary("إعادة المسار للبداية: التشغيل التالي يجلب كل السجلات (آمن للتكرار)");
    }

    private static void MapOutbound(RouteGroupBuilder outbound)
    {
        outbound.MapGet("", async ([AsParameters] OutboundQueueRequest r, IQueryHandler<GetOutboundQueueQuery, OutboundQueueView> h, CancellationToken ct) =>
                (await h.Handle(new GetOutboundQueueQuery(new PageRequest(r.Page, r.PageSize), r.Status), ct)).ToOk())
            .RequirePermission(Permissions.Integration.SyncRead)
            .WithSummary("طابور المستندات الصادرة إلى أنظمة الشركة بأعداد كل حالة");

        outbound.MapPost("{id:guid}/retry", async (Guid id, ICommandHandler<RetryOutboundDocumentCommand> h, CancellationToken ct) =>
                (await h.Handle(new RetryOutboundDocumentCommand(id), ct)).ToNoContent())
            .RequirePermission(Permissions.Integration.Manage)
            .WithSummary("إعادة إرسال مستند مرفوض أو متوقف بمعرّفه نفسه (لا ترحيل مكرر)");
    }
}
