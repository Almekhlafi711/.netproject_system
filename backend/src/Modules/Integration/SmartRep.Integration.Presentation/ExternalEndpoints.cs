using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.Integration.Application.Clients;
using SmartRep.Integration.Domain;

namespace SmartRep.Integration.Presentation;

/// <summary>ثوابت واجهة الأنظمة الخارجية: مخطط المصادقة بالمفتاح وأسماء الـ Claims وسياسة حد المعدل.</summary>
public static class ExternalApi
{
    public const string Scheme = "ApiKey";
    public const string Header = "X-Api-Key";
    public const string ClientIdClaim = "client_id";
    public const string ClientNameClaim = "client_name";
    public const string ScopeClaim = "scope";
    public const string RateLimitPolicy = "external-api";
}

public sealed record AcknowledgeRequest(string ErpReference);

public sealed record ExternalPing(Guid ClientId, string Client, IReadOnlyList<string> Scopes, DateTime ServerTimeUtc);

/// <summary>
/// واجهة الأنظمة الخارجية تحت <c>/api/v1/external</c> (FR-42): بمفتاح العميل في الترويسة <c>X-Api-Key</c> لا بجلسة مستخدم،
/// وكل نقطة تتطلب نطاقها صراحة، وحد معدل لكل عميل.
/// </summary>
public static class ExternalEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var external = api.MapGroup("external").WithTags("External API")
            .RequireAuthorization(p => p.AddAuthenticationSchemes(ExternalApi.Scheme).RequireAuthenticatedUser())
            .RequireRateLimiting(ExternalApi.RateLimitPolicy);

        external.MapGet("ping", (ClaimsPrincipal client, TimeProvider time) => TypedResults.Ok(new ExternalPing(
                Guid.Parse(client.FindFirstValue(ExternalApi.ClientIdClaim)!), client.FindFirstValue(ExternalApi.ClientNameClaim)!,
                client.FindAll(ExternalApi.ScopeClaim).Select(c => c.Value).ToList(), time.GetUtcNow().UtcDateTime)))
            .WithSummary("فحص المفتاح: اسم العميل ونطاقاته ووقت الخادم");

        external.MapGet("batches", async (DateOnly? since, string? status, int? take, ClaimsPrincipal client,
                IQueryHandler<ListExternalBatchesQuery, IReadOnlyList<ExternalBatchSummary>> h, CancellationToken ct) =>
                (await h.Handle(new ListExternalBatchesQuery(CompanyOf(client), since, status, take ?? 100), ct)).ToOk())
            .RequireScope(ApiScopes.BatchesRead)
            .WithSummary("دفعات الأيام المغلقة (Pending للمنتظرة) مرتبة بالتاريخ");

        external.MapGet("batches/{id:guid}", async (Guid id, ClaimsPrincipal client, IQueryHandler<GetExternalBatchQuery, ExternalBatch> h, CancellationToken ct) =>
                (await h.Handle(new GetExternalBatchQuery(CompanyOf(client), id), ct)).ToOk())
            .RequireScope(ApiScopes.BatchesRead)
            .WithSummary("دفعة بأسطرها كما حُفظت (فواتير وسندات ومرتجعات وإشعارات دائنة)");

        external.MapPost("batches/{id:guid}/ack", async (Guid id, AcknowledgeRequest r, ClaimsPrincipal client,
                ICommandHandler<AcknowledgeBatchCommand, AcknowledgeResult> h, CancellationToken ct) =>
                (await h.Handle(new AcknowledgeBatchCommand(CompanyOf(client), client.FindFirstValue(ExternalApi.ClientNameClaim)!, id, r.ErpReference), ct)).ToOk())
            .RequireScope(ApiScopes.BatchesAcknowledge)
            .WithSummary("تأكيد ترحيل الدفعة بمرجع قيدها؛ التكرار يعيد المرجع الأول (BR-21)");
    }

    private static Guid CompanyOf(ClaimsPrincipal client) => Guid.Parse(client.FindFirstValue(SmartRepClaimTypes.CompanyId)!);

    private static TBuilder RequireScope<TBuilder>(this TBuilder builder, string scope)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(p => p.AddAuthenticationSchemes(ExternalApi.Scheme).RequireClaim(ExternalApi.ScopeClaim, scope));
}
