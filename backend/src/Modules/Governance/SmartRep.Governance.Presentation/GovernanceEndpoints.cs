using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Application.Audit;
using SmartRep.Governance.Application.Policies;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Governance.Presentation;

public sealed record AuditLogListRequest(
    int Page = 1,
    int PageSize = PageRequest.DefaultPageSize,
    string? Module = null,
    string? EntityType = null,
    string? EntityId = null,
    Guid? UserId = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    string? RootEntityType = null,
    string? RootEntityId = null);

public sealed record UpdatePolicyRequest(string Value);

/// <summary>نقاط API الحوكمة تحت <c>/api/v1/gov</c>.</summary>
public static class GovernanceEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var gov = api.MapGroup("gov");

        // ---------- سجل التدقيق (قراءة فقط: لا يوجد أي مسار للتعديل أو الحذف) ----------
        gov.MapGet("audit-logs", async (
                [AsParameters] AuditLogListRequest r,
                IQueryHandler<GetAuditLogsQuery, PagedResult<AuditLogResponse>> handler,
                CancellationToken ct) =>
            {
                var query = new GetAuditLogsQuery(
                    new PageRequest(r.Page, r.PageSize), r.Module, r.EntityType, r.EntityId, r.UserId, r.FromUtc, r.ToUtc, r.RootEntityType, r.RootEntityId);
                return (await handler.Handle(query, ct)).ToOk();
            })
            .RequirePermission(Permissions.Governance.AuditRead)
            .WithTags("Governance - Audit")
            .WithName("GetAuditLogs")
            .WithSummary("مراجعة سجل التدقيق مع الفلاتر");

        // ---------- السياسات القابلة للتهيئة ----------
        var policies = gov.MapGroup("policies").WithTags("Governance - Policies");

        policies.MapGet("", async (string? category, IQueryHandler<GetPoliciesQuery, IReadOnlyList<PolicyResponse>> handler, CancellationToken ct) =>
                (await handler.Handle(new GetPoliciesQuery(category), ct)).ToOk())
            .RequireAnyPermission(Permissions.Governance.PoliciesTechnical, Permissions.Governance.PoliciesBusiness)
            .WithName("GetPolicies")
            .WithSummary("السياسات القابلة للتهيئة في الفئات التي يضبطها المستخدم");

        policies.MapPut("{key}", async (string key, UpdatePolicyRequest request, ICommandHandler<UpdatePolicyCommand> handler, CancellationToken ct) =>
                (await handler.Handle(new UpdatePolicyCommand(key, request.Value), ct)).ToNoContent())
            .RequireAnyPermission(Permissions.Governance.PoliciesTechnical, Permissions.Governance.PoliciesBusiness)
            .WithName("UpdatePolicy")
            .WithSummary("تعديل قيمة سياسة: التقنية للمسؤولَين والتجارية للمدير العام (403 لغير صاحب فئتها)")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
