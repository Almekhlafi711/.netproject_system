using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Distribution.Application.Operations;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Distribution.Presentation;

public sealed record OrderListRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null, Guid? PartnerId = null, string? Status = null, DateOnly? From = null, DateOnly? To = null);

/// <summary>نقاط قناة الموزعين والوكلاء تحت <c>/api/v1/distribution</c>. المستندات المالية تشترط Idempotency-Key (NFR-12).</summary>
public static class DistributionEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var dist = api.MapGroup("distribution").WithTags("Distribution");
        var read = Permissions.Distribution.Read;
        var manage = Permissions.Distribution.Manage;

        dist.MapGet("overview", async (DateOnly? from, DateOnly? to, IQueryHandler<GetDistributionOverviewQuery, DistributionOverview> h, CancellationToken ct) =>
                (await h.Handle(new GetDistributionOverviewQuery(from, to), ct)).ToOk())
            .RequirePermission(read).WithSummary("لوحة القناة: مسحوبات كل شريك وتحصيله ورصيده ومتأخره، والشحن والترويج");

        dist.MapGet("catalog/{partnerId:guid}", async (Guid partnerId, IQueryHandler<GetOrderCatalogQuery, OrderCatalog> h, CancellationToken ct) =>
                (await h.Handle(new GetOrderCatalogQuery(partnerId), ct)).ToOk())
            .RequirePermission(manage).WithSummary("كتالوج طلبية الشريك: الأسعار ورصيد المستودع وشروطه وحده المتاح وشرائح حوافزه");

        dist.MapGet("partners/{partnerId:guid}/account", async (Guid partnerId, IQueryHandler<GetPartnerAccountQuery, PartnerAccount> h, CancellationToken ct) =>
                (await h.Handle(new GetPartnerAccountQuery(partnerId), ct)).ToOk())
            .RequirePermission(read).WithSummary("كشف حساب الشريك وأعمار دينه ومتوسط مدة سداده");

        dist.MapGet("orders", async ([AsParameters] OrderListRequest r, IQueryHandler<GetPartnerOrdersQuery, PagedResult<OrderRow>> h, CancellationToken ct) =>
                (await h.Handle(new GetPartnerOrdersQuery(new PageRequest(r.Page, r.PageSize, r.Search), r.PartnerId, r.Status, r.From, r.To), ct)).ToOk())
            .RequirePermission(read).WithSummary("طلبيات الشركاء");

        dist.MapGet("orders/{id:guid}", async (Guid id, IQueryHandler<GetPartnerOrderQuery, OrderDetail> h, CancellationToken ct) =>
                (await h.Handle(new GetPartnerOrderQuery(id), ct)).ToOk())
            .RequirePermission(read).WithSummary("تفصيل طلبية بسطورها وتحصيلاتها ومرتجعاتها وشحناتها");

        dist.MapPost("orders/preview", async (PreviewPartnerOrderQuery q, IQueryHandler<PreviewPartnerOrderQuery, OrderPreview> h, CancellationToken ct) =>
                (await h.Handle(q, ct)).ToOk())
            .RequirePermission(manage)
            .WithSummary("معاينة الطلبية قبل إدخالها: صافي ربحها المتوقع ووضعها الائتماني (FR-30)");

        dist.MapPost("orders", async (CreatePartnerOrderCommand c, ICommandHandler<CreatePartnerOrderCommand, OrderResult> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToCreated(r => $"/api/v1/distribution/orders/{r.Id}"))
            .RequirePermission(manage).AddEndpointFilter<IdempotencyFilter>().WithSummary("طلبية شريك: تُصرف من المستودع، أو تنتظر الاعتماد إن تجاوزت حده الائتماني (BR-06)");

        dist.MapPost("orders/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelPartnerOrderCommand> h, CancellationToken ct) =>
                (await h.Handle(new CancelPartnerOrderCommand(id), ct)).ToNoContent())
            .RequirePermission(manage).WithSummary("إلغاء طلبية بانتظار الاعتماد");

        dist.MapPost("receipts", async (CreatePartnerReceiptCommand c, ICommandHandler<CreatePartnerReceiptCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToOk())
            .RequirePermission(manage).AddEndpointFilter<IdempotencyFilter>().WithSummary("تحصيل من شريك موزَّع على طلبياته (BR-08)");

        dist.MapPost("returns", async (CreatePartnerReturnCommand c, ICommandHandler<CreatePartnerReturnCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToOk())
            .RequirePermission(manage).AddEndpointFilter<IdempotencyFilter>().WithSummary("مرتجع شريك بقيمة الطلبية الأصلية؛ السليم يعود للمستودع");

        dist.MapPost("shipments", async (RecordShipmentCommand c, ICommandHandler<RecordShipmentCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToOk())
            .RequirePermission(manage).AddEndpointFilter<IdempotencyFilter>().WithSummary("شحنة نقل لطلبيات شريك وتكلفتها");

        dist.MapPost("campaigns", async (RecordCampaignCommand c, ICommandHandler<RecordCampaignCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToOk())
            .RequirePermission(manage).AddEndpointFilter<IdempotencyFilter>().WithSummary("حملة ترويجية في منطقة الشريك");

        dist.MapGet("documents", async (Guid? partnerId, IQueryHandler<GetChannelDocumentsQuery, ChannelDocuments> h, CancellationToken ct) =>
                (await h.Handle(new GetChannelDocumentsQuery(partnerId), ct)).ToOk())
            .RequirePermission(read).WithSummary("سندات القبض والمرتجعات والشحنات والحملات");
    }
}
