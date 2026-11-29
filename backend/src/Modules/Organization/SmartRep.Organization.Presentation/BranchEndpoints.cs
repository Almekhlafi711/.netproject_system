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

/// <summary>جسم طلب تعديل الفرع (المعرّف يأتي من الرابط لا من الجسم).</summary>
public sealed record UpdateBranchRequest(string Name, string? City, string? Address, string? Phone);

/// <summary>
/// نقاط API الفروع. نمط REST: GET للقراءة، POST للإنشاء (201 + Location)، PUT للتعديل،
/// POST على إجراء صريح (deactivate) بدل DELETE لأن العملية إيقاف لا حذف.
/// كل نقطة محمية بصلاحية من فهرس الصلاحيات.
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

        branches.MapPost("", async (
                CreateBranchCommand command,
                ICommandHandler<CreateBranchCommand, Guid> handler,
                CancellationToken ct) =>
            {
                var result = await handler.Handle(command, ct);
                return result.ToCreated(id => $"/api/v1/org/branches/{id}");
            })
            .RequirePermission(Permissions.Organization.Manage)
            .WithName("CreateBranch")
            .WithSummary("إنشاء فرع جديد")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        branches.MapPut("{id:guid}", async (
                Guid id,
                UpdateBranchRequest request,
                ICommandHandler<UpdateBranchCommand> handler,
                CancellationToken ct) =>
            {
                var command = new UpdateBranchCommand(id, request.Name, request.City, request.Address, request.Phone);
                return (await handler.Handle(command, ct)).ToNoContent();
            })
            .RequirePermission(Permissions.Organization.Manage)
            .WithName("UpdateBranch")
            .WithSummary("تعديل بيانات فرع");

        branches.MapPost("{id:guid}/deactivate", async (
                Guid id,
                ICommandHandler<DeactivateBranchCommand> handler,
                CancellationToken ct) => (await handler.Handle(new DeactivateBranchCommand(id), ct)).ToNoContent())
            .RequirePermission(Permissions.Organization.Manage)
            .WithName("DeactivateBranch")
            .WithSummary("إيقاف فرع (لا يُحذف حفاظاً على تاريخه)")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }
}
