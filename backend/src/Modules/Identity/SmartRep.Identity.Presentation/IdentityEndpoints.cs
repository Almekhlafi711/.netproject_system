using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Users;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Identity.Presentation;

public sealed record UserListRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null, bool? IsActive = null, string? Role = null);

public sealed record UpdateUserAccessRequest(IReadOnlyList<string> Roles, ScopeLevel ScopeLevel, Guid? BranchId, Guid? TeamId, Guid? WarehouseId);

public sealed record SetActiveRequest(bool IsActive);

public sealed record ResetPasswordRequest(string TemporaryPassword);

public sealed record UpdateRolePermissionsRequest(IReadOnlyList<string> Permissions);

public sealed record SetDeviceStatusRequest(bool IsApproved, bool IsBlocked);

/// <summary>إدارة المستخدمين والأدوار والأجهزة تحت <c>/api/v1/identity</c> (لمسؤول النظام).</summary>
public static class IdentityEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var identity = api.MapGroup("identity");

        // ---------- المستخدمون ----------
        var users = identity.MapGroup("users").WithTags("Identity - Users");

        users.MapGet("", async ([AsParameters] UserListRequest r, IQueryHandler<GetUsersQuery, PagedResult<UserListItem>> handler, CancellationToken ct) =>
                (await handler.Handle(new GetUsersQuery(new PageRequest(r.Page, r.PageSize, r.Search), r.IsActive, r.Role), ct)).ToOk())
            .RequirePermission(Permissions.Identity.UsersRead)
            .WithName("GetUsers")
            .WithSummary("قائمة المستخدمين");

        users.MapPost("", async (CreateUserCommand command, ICommandHandler<CreateUserCommand, Guid> handler, CancellationToken ct) =>
                (await handler.Handle(command, ct)).ToCreated(id => $"/api/v1/identity/users/{id}"))
            .RequirePermission(Permissions.Identity.UsersManage)
            .WithName("CreateUser")
            .WithSummary("إنشاء مستخدم بكلمة مرور مؤقتة")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        users.MapPut("{id:guid}/access", async (Guid id, UpdateUserAccessRequest r, ICommandHandler<UpdateUserAccessCommand> handler, CancellationToken ct) =>
                (await handler.Handle(new UpdateUserAccessCommand(id, r.Roles, r.ScopeLevel, r.BranchId, r.TeamId, r.WarehouseId), ct)).ToNoContent())
            .RequirePermission(Permissions.Identity.UsersManage)
            .WithName("UpdateUserAccess")
            .WithSummary("تعديل أدوار المستخدم ونطاق بياناته (يُبطل جلساته الحالية)");

        users.MapPut("{id:guid}/active", async (Guid id, SetActiveRequest r, ICommandHandler<SetUserActiveCommand> handler, CancellationToken ct) =>
                (await handler.Handle(new SetUserActiveCommand(id, r.IsActive), ct)).ToNoContent())
            .RequirePermission(Permissions.Identity.UsersManage)
            .WithName("SetUserActive")
            .WithSummary("إيقاف أو تفعيل مستخدم");

        users.MapPost("{id:guid}/reset-password", async (Guid id, ResetPasswordRequest r, ICommandHandler<ResetUserPasswordCommand> handler, CancellationToken ct) =>
                (await handler.Handle(new ResetUserPasswordCommand(id, r.TemporaryPassword), ct)).ToNoContent())
            .RequirePermission(Permissions.Identity.UsersManage)
            .WithName("ResetUserPassword")
            .WithSummary("إعادة تعيين كلمة مرور مستخدم");

        users.MapGet("{id:guid}/devices", async (Guid id, IQueryHandler<GetUserDevicesQuery, IReadOnlyList<DeviceResponse>> handler, CancellationToken ct) =>
                (await handler.Handle(new GetUserDevicesQuery(id), ct)).ToOk())
            .RequirePermission(Permissions.Identity.UsersRead)
            .WithName("GetUserDevices")
            .WithSummary("أجهزة المستخدم المسجلة");

        users.MapPut("{id:guid}/devices/{deviceId:guid}", async (Guid id, Guid deviceId, SetDeviceStatusRequest r, ICommandHandler<SetDeviceStatusCommand> handler, CancellationToken ct) =>
                (await handler.Handle(new SetDeviceStatusCommand(id, deviceId, r.IsApproved, r.IsBlocked), ct)).ToNoContent())
            .RequirePermission(Permissions.Identity.UsersManage)
            .WithName("SetDeviceStatus")
            .WithSummary("اعتماد جهاز أو حظره");

        // ---------- الأدوار والصلاحيات ----------
        var roles = identity.MapGroup("roles").WithTags("Identity - Roles");

        roles.MapGet("", async (IQueryHandler<GetRolesQuery, IReadOnlyList<RoleResponse>> handler, CancellationToken ct) =>
                (await handler.Handle(new GetRolesQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Identity.UsersRead)
            .WithName("GetRoles")
            .WithSummary("الأدوار وصلاحياتها");

        roles.MapPut("{id:guid}/permissions", async (Guid id, UpdateRolePermissionsRequest r, ICommandHandler<UpdateRolePermissionsCommand> handler, CancellationToken ct) =>
                (await handler.Handle(new UpdateRolePermissionsCommand(id, r.Permissions), ct)).ToNoContent())
            .RequirePermission(Permissions.Identity.RolesManage)
            .WithName("UpdateRolePermissions")
            .WithSummary("تعديل صلاحيات دور (مع فحص فصل المهام)");

        identity.MapGet("access-options", async (IQueryHandler<GetAccessOptionsQuery, AccessOptions> handler, CancellationToken ct) =>
                (await handler.Handle(new GetAccessOptionsQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Identity.UsersRead)
            .WithTags("Identity - Users")
            .WithName("GetAccessOptions")
            .WithSummary("خيارات شاشة المستخدمين: الأدوار بصلاحياتها، والفروع والفرق والمستودعات، والصلاحيات المتعارضة");

        identity.MapGet("permissions", async (IQueryHandler<GetPermissionCatalogQuery, IReadOnlyList<PermissionDefinition>> handler, CancellationToken ct) =>
                (await handler.Handle(new GetPermissionCatalogQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Identity.UsersRead)
            .WithTags("Identity - Roles")
            .WithName("GetPermissionCatalog")
            .WithSummary("فهرس صلاحيات النظام");
    }
}
