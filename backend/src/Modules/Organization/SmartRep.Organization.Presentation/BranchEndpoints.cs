using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.Organization.Application.Branches;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Organization.Presentation;

/// <summary>معاملات قائمة الفروع من رابط الطلب: ?page=1&amp;pageSize=20&amp;search=صنعاء&amp;isActive=true</summary>
public sealed record BranchListRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null, bool? IsActive = null);

/// <summary>
/// نقاط API الفروع: قراءة فقط. الفروع نسخة من مجال المحاسبة في الـ ERP (ADR-0007): تُنشأ وتُعدَّل وتُوقف بالمزامنة وحدها،
/// وتُشغَّل المزامنة عند الطلب من لوحة التكامل (<c>POST /api/v1/integration/sync/run</c>).
/// </summary>
internal static class BranchEndpoints
{
    public static void Map(IEndpointRouteBuilder org)
    {
        var branches = org.MapGroup("branches").WithTags("Organization - Branches");

        branches.MapGet("", async (
                [AsParameters] BranchListRequest request,
                IQueryHandler<GetBranchesQuery, PagedResult<BranchResponse>> handler,
                CancellationToken ct) =>
            {
                var query = new GetBranchesQuery(new PageRequest(request.Page, request.PageSize, request.Search), request.IsActive);
                return (await handler.Handle(query, ct)).ToOk();
            })
            .RequirePermission(Permissions.Organization.Read)
            .WithName("GetBranches")
            .WithSummary("قائمة الفروع ضمن نطاق المستخدم");

        branches.MapGet("{id:guid}", async (
                Guid id,
                IQueryHandler<GetBranchByIdQuery, BranchResponse> handler,
                CancellationToken ct) => (await handler.Handle(new GetBranchByIdQuery(id), ct)).ToOk())
            .RequirePermission(Permissions.Organization.Read)
            .WithName("GetBranchById")
            .WithSummary("بيانات فرع واحد");
    }
}
