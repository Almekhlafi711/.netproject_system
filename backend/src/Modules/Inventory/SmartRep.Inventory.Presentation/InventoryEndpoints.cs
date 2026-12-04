using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.Inventory.Application;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Inventory.Presentation;

public sealed record MovementListRequest(
    int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null, Guid? LocationId = null, Guid? ProductId = null,
    MovementType? Type = null, DateOnly? From = null, DateOnly? To = null);

public sealed record LoadRequestBody(IReadOnlyList<QtyLine>? Lines, string? Notes);

public sealed record ReasonBody(string Reason);

public sealed record ReceiveBody(IReadOnlyList<QtyLine>? Lines, string? Note);

public sealed record CountReviewBody(bool Approve, string? Note);

/// <summary>نقاط API وحدة المخزون تحت <c>/api/v1/inventory</c>.</summary>
public static class InventoryEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var inv = api.MapGroup("inventory").WithTags("Inventory");

        inv.MapGet("overview", async (IQueryHandler<GetOverviewQuery, InventoryOverview> h, CancellationToken ct) => (await h.Handle(new GetOverviewQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Inventory.Read).WithSummary("لوحة المخزون: القيمة، في الطريق، المعلّق، الأصناف الحرجة");

        inv.MapGet("locations", async (IQueryHandler<GetLocationsQuery, IReadOnlyList<LocationSummary>> h, CancellationToken ct) => (await h.Handle(new GetLocationsQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Inventory.Read).WithSummary("المستودعات والسيارات بأرصدتها وقيمها");

        inv.MapPost("locations", async (CreateLocationCommand c, ICommandHandler<CreateLocationCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToCreated(id => $"/api/v1/inventory/locations/{id}"))
            .RequirePermission(Permissions.Inventory.TransferExecute).WithSummary("تعريف مستودع أو سيارة مندوب");

        inv.MapGet("balances", async (Guid? locationId, bool? includeZero, IQueryHandler<GetBalancesQuery, IReadOnlyList<BalanceRow>> h, CancellationToken ct) =>
                (await h.Handle(new GetBalancesQuery(locationId, includeZero ?? false), ct)).ToOk())
            .RequirePermission(Permissions.Inventory.Read).WithSummary("الأرصدة بالقيمة (ناتجة من الحركات BR-09)");

        inv.MapGet("movements", async ([AsParameters] MovementListRequest r, IQueryHandler<GetMovementsQuery, PagedResult<MovementRow>> h, CancellationToken ct) =>
                (await h.Handle(new GetMovementsQuery(new PageRequest(r.Page, r.PageSize, r.Search), r.LocationId, r.ProductId, r.Type, r.From, r.To), ct)).ToOk())
            .RequirePermission(Permissions.Inventory.Read).WithSummary("دفتر حركات المخزون");

        inv.MapGet("my-van", async (IQueryHandler<GetMyVanQuery, MyVan> h, CancellationToken ct) => (await h.Handle(new GetMyVanQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Inventory.Read).WithSummary("سيارة المندوب: رصيدها وما في الطريق إليها");

        // ---------- طلبات المخزون ----------
        var requests = inv.MapGroup("requests");
        requests.MapGet("", async (RequestStatus? status, IQueryHandler<GetRequestsQuery, IReadOnlyList<RequestResponse>> h, CancellationToken ct) =>
                (await h.Handle(new GetRequestsQuery(status), ct)).ToOk())
            .RequirePermission(Permissions.Inventory.Read).WithSummary("طلبات المخزون");
        requests.MapPost("", async (SubmitRequestCommand c, ICommandHandler<SubmitRequestCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToCreated(id => $"/api/v1/inventory/requests/{id}"))
            .RequirePermission(Permissions.Inventory.RequestCreate).WithSummary("طلب مخزون لسيارتي");
        requests.MapPost("{id:guid}/cancel", async (Guid id, ICommandHandler<CancelRequestCommand> h, CancellationToken ct) => (await h.Handle(new CancelRequestCommand(id), ct)).ToNoContent())
            .RequirePermission(Permissions.Inventory.RequestCreate).WithSummary("إلغاء طلبي قبل تحميله");
        requests.MapPost("{id:guid}/load", async (Guid id, LoadRequestBody b, ICommandHandler<LoadRequestCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(new LoadRequestCommand(id, b.Lines, b.Notes), ct)).ToOk())
            .RequirePermission(Permissions.Inventory.LoadingExecute).WithSummary("تحميل الطلب: خروج من المستودع إلى «في الطريق»");
        requests.MapPost("{id:guid}/reject", async (Guid id, ReasonBody b, ICommandHandler<RejectRequestCommand> h, CancellationToken ct) =>
                (await h.Handle(new RejectRequestCommand(id, b.Reason), ct)).ToNoContent())
            .RequirePermission(Permissions.Inventory.LoadingExecute).WithSummary("رفض الطلب بسبب");

        // ---------- التحويلات ----------
        var transfers = inv.MapGroup("transfers");
        transfers.MapGet("", async (TransferStatus? status, IQueryHandler<GetTransfersQuery, IReadOnlyList<TransferResponse>> h, CancellationToken ct) =>
                (await h.Handle(new GetTransfersQuery(status), ct)).ToOk())
            .RequirePermission(Permissions.Inventory.Read).WithSummary("التحويلات والتحميل والإرجاع");
        transfers.MapPost("", async (CreateTransferCommand c, ICommandHandler<CreateTransferCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToCreated(id => $"/api/v1/inventory/transfers/{id}"))
            .RequirePermission(Permissions.Inventory.TransferExecute).WithSummary("تحويل بين موقعين أو إرجاع للمستودع");
        transfers.MapPost("{id:guid}/receive", async (Guid id, ReceiveBody b, ICommandHandler<ReceiveTransferCommand, TransferStatus> h, CancellationToken ct) =>
                (await h.Handle(new ReceiveTransferCommand(id, b.Lines, b.Note), ct)).ToOk())
            .RequirePermission(Permissions.Inventory.ReceiptConfirm).WithSummary("تأكيد الاستلام (النقص يبقى فرقاً بانتظار الاعتماد)");
        transfers.MapPost("{id:guid}/settle", async (Guid id, ICommandHandler<SettleVarianceCommand> h, CancellationToken ct) =>
                (await h.Handle(new SettleVarianceCommand(id), ct)).ToNoContent())
            .RequirePermission(Permissions.Inventory.AdjustmentApprove).WithSummary("اعتماد فروق الاستلام (BR-02)");

        // ---------- الجرد ----------
        var counts = inv.MapGroup("counts");
        counts.MapGet("", async (CountStatus? status, IQueryHandler<GetCountsQuery, IReadOnlyList<CountResponse>> h, CancellationToken ct) =>
                (await h.Handle(new GetCountsQuery(status), ct)).ToOk())
            .RequirePermission(Permissions.Inventory.Read).WithSummary("الجرد (أعمى للعادّ قبل المراجعة)");
        counts.MapPost("", async (SubmitCountCommand c, ICommandHandler<SubmitCountCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToCreated(id => $"/api/v1/inventory/counts/{id}"))
            .RequirePermission(Permissions.Inventory.CountPerform).WithSummary("تسليم جرد السيارة");
        counts.MapPost("{id:guid}/review", async (Guid id, CountReviewBody b, ICommandHandler<ReviewCountCommand> h, CancellationToken ct) =>
                (await h.Handle(new ReviewCountCommand(id, b.Approve, b.Note), ct)).ToNoContent())
            .RequirePermission(Permissions.Inventory.AdjustmentApprove).WithSummary("اعتماد الجرد: حركة تسوية لكل فرق (BR-09)");
    }
}
