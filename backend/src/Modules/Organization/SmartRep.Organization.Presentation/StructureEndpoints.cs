using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.Organization.Application.Companies;
using SmartRep.Organization.Application.Teams;
using SmartRep.Organization.Application.Territories;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Organization.Presentation;

public sealed record StructureListRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null, Guid? BranchId = null);

public sealed record UpdateCompanyRequest(string Name, string? TaxNumber);

public sealed record UpdateTeamRequest(string Name, Guid? TerritoryId);

public sealed record UpdateTerritoryRequest(string Name, string? Description);

/// <summary>نقاط API الشركة والمناطق البيعية والفرق.</summary>
internal static class StructureEndpoints
{
    public static void Map(IEndpointRouteBuilder org)
    {
        // ---------- الشركة ----------
        var company = org.MapGroup("company").WithTags("Organization - Company");

        company.MapGet("", async (IQueryHandler<GetMyCompanyQuery, CompanyResponse> handler, CancellationToken ct) =>
                (await handler.Handle(new GetMyCompanyQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Organization.Read)
            .WithName("GetMyCompany")
            .WithSummary("بيانات شركة المستخدم الحالي");

        company.MapPut("{id:guid}", async (Guid id, UpdateCompanyRequest request, ICommandHandler<UpdateCompanyCommand> handler, CancellationToken ct) =>
                (await handler.Handle(new UpdateCompanyCommand(id, request.Name, request.TaxNumber), ct)).ToNoContent())
            .RequirePermission(Permissions.Organization.Manage)
            .WithName("UpdateCompany")
            .WithSummary("تعديل اسم الشركة ورقمها الضريبي");

        // ---------- المناطق البيعية ----------
        var territories = org.MapGroup("territories").WithTags("Organization - Territories");

        territories.MapGet("", async (
                [AsParameters] StructureListRequest request,
                IQueryHandler<GetTerritoriesQuery, PagedResult<TerritoryResponse>> handler,
                CancellationToken ct) =>
            {
                var query = new GetTerritoriesQuery(new PageRequest(request.Page, request.PageSize, request.Search), request.BranchId);
                return (await handler.Handle(query, ct)).ToOk();
            })
            .RequirePermission(Permissions.Organization.Read)
            .WithName("GetTerritories")
            .WithSummary("قائمة المناطق البيعية");

        territories.MapPost("", async (CreateTerritoryCommand command, ICommandHandler<CreateTerritoryCommand, Guid> handler, CancellationToken ct) =>
                (await handler.Handle(command, ct)).ToCreated(id => $"/api/v1/org/territories/{id}"))
            .RequirePermission(Permissions.Organization.Manage)
            .WithName("CreateTerritory")
            .WithSummary("إنشاء منطقة بيعية")
            .ProducesValidationProblem();

        territories.MapPut("{id:guid}", async (Guid id, UpdateTerritoryRequest request, ICommandHandler<UpdateTerritoryCommand> handler, CancellationToken ct) =>
                (await handler.Handle(new UpdateTerritoryCommand(id, request.Name, request.Description), ct)).ToNoContent())
            .RequirePermission(Permissions.Organization.Manage)
            .WithName("UpdateTerritory")
            .WithSummary("تعديل اسم المنطقة ووصفها");

        territories.MapPost("{id:guid}/deactivate", async (Guid id, ICommandHandler<DeactivateTerritoryCommand> handler, CancellationToken ct) =>
                (await handler.Handle(new DeactivateTerritoryCommand(id), ct)).ToNoContent())
            .RequirePermission(Permissions.Organization.Manage)
            .WithName("DeactivateTerritory")
            .WithSummary("إيقاف منطقة لا تغطيها فرق نشطة");

        // ---------- الفرق ----------
        var teams = org.MapGroup("teams").WithTags("Organization - Teams");

        teams.MapGet("", async (
                [AsParameters] StructureListRequest request,
                IQueryHandler<GetTeamsQuery, PagedResult<TeamResponse>> handler,
                CancellationToken ct) =>
            {
                var query = new GetTeamsQuery(new PageRequest(request.Page, request.PageSize, request.Search), request.BranchId);
                return (await handler.Handle(query, ct)).ToOk();
            })
            .RequirePermission(Permissions.Organization.Read)
            .WithName("GetTeams")
            .WithSummary("قائمة فرق المبيعات");

        teams.MapPost("", async (CreateTeamCommand command, ICommandHandler<CreateTeamCommand, Guid> handler, CancellationToken ct) =>
                (await handler.Handle(command, ct)).ToCreated(id => $"/api/v1/org/teams/{id}"))
            .RequirePermission(Permissions.Organization.Manage)
            .WithName("CreateTeam")
            .WithSummary("إنشاء فريق مبيعات")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        teams.MapPut("{id:guid}", async (Guid id, UpdateTeamRequest request, ICommandHandler<UpdateTeamCommand> handler, CancellationToken ct) =>
                (await handler.Handle(new UpdateTeamCommand(id, request.Name, request.TerritoryId), ct)).ToNoContent())
            .RequirePermission(Permissions.Organization.Manage)
            .WithName("UpdateTeam")
            .WithSummary("تعديل اسم الفريق ومنطقته");

        teams.MapPost("{id:guid}/deactivate", async (Guid id, ICommandHandler<DeactivateTeamCommand> handler, CancellationToken ct) =>
                (await handler.Handle(new DeactivateTeamCommand(id), ct)).ToNoContent())
            .RequirePermission(Permissions.Organization.Manage)
            .WithName("DeactivateTeam")
            .WithSummary("إيقاف فريق فارغ (المشرف والمناديب يُوزَّعون من شاشة توزيع الفرق)");
    }
}
