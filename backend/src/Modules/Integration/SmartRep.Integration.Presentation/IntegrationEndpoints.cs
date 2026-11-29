using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.Integration.Application.Clients;
using SmartRep.Integration.Application.Erp;

namespace SmartRep.Integration.Presentation;

public sealed record ExportDayRequest(DateOnly Date);

public sealed record CreateApiClientRequest(string Name, string? Notes, IReadOnlyList<string> Scopes, int? ExpiresInDays);

public sealed record RevokeApiClientRequest(string Reason);

/// <summary>نقاط API التكامل مع ERP تحت <c>/api/v1/erp</c> (لمسؤول التكامل)، وعملاء الـ API تحت <c>/api/v1/integration/clients</c>.</summary>
public static class IntegrationEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var erp = api.MapGroup("erp").WithTags("Integration").RequirePermission(Permissions.Integration.Manage);

        erp.MapGet("board", async (IQueryHandler<GetErpBoardQuery, ErpBoard> h, CancellationToken ct) => (await h.Handle(new GetErpBoardQuery(), ct)).ToOk())
            .WithSummary("حالة الاتصال بـ ERP، والأيام غير المصدَّرة، وسجل الدفعات (FR-42)");

        erp.MapPost("export", async (ExportDayRequest r, ICommandHandler<ExportDayCommand, IReadOnlyList<ExportResult>> h, CancellationToken ct) =>
                (await h.Handle(new ExportDayCommand(r.Date), ct)).ToOk())
            .WithSummary("تصدير يوم عمل منقضٍ لكل الفروع (دفعة واحدة لكل فرع ويوم، BR-21)");

        erp.MapPost("batches/{id:guid}/resend", async (Guid id, ICommandHandler<ResendBatchCommand, ExportResult> h, CancellationToken ct) =>
                (await h.Handle(new ResendBatchCommand(id), ct)).ToOk())
            .WithSummary("إعادة إرسال دفعة متعثرة بمعرّفها نفسه (لا ترحيل مكرر)");

        var clients = api.MapGroup("integration/clients").WithTags("Integration").RequirePermission(Permissions.Integration.ClientsManage);

        clients.MapGet("", async (IQueryHandler<GetApiClientsQuery, ApiClientsBoard> h, CancellationToken ct) => (await h.Handle(new GetApiClientsQuery(), ct)).ToOk())
            .WithSummary("عملاء الـ API بنطاقاتهم وحالتهم وآخر استخدام");

        clients.MapPost("", async (CreateApiClientRequest r, ICommandHandler<CreateApiClientCommand, ApiClientIssued> h, CancellationToken ct) =>
                (await h.Handle(new CreateApiClientCommand(r.Name, r.Notes, r.Scopes ?? [], r.ExpiresInDays), ct)).ToOk())
            .WithSummary("إصدار عميل بمفتاح يظهر في هذا الرد فقط");

        clients.MapPost("{id:guid}/rotate", async (Guid id, ICommandHandler<RotateApiClientKeyCommand, ApiClientIssued> h, CancellationToken ct) =>
                (await h.Handle(new RotateApiClientKeyCommand(id), ct)).ToOk())
            .WithSummary("مفتاح جديد يُبطل السابق فوراً");

        clients.MapPost("{id:guid}/revoke", async (Guid id, RevokeApiClientRequest r, ICommandHandler<RevokeApiClientCommand> h, CancellationToken ct) =>
                (await h.Handle(new RevokeApiClientCommand(id, r.Reason), ct)).ToNoContent())
            .WithSummary("إلغاء نهائي بسببه");

        ExternalEndpoints.Map(api);
        CompanySystemsEndpoints.Map(api);
    }
}
