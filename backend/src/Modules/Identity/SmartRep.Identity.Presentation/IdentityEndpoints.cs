using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Access;
using SmartRep.Identity.Application.Salespersons;
using SmartRep.Identity.Application.Users;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Identity.Presentation;

public sealed record UserListRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null, bool? IsActive = null, string? Role = null);

/// <summary>تعديل وصول المستخدم. <see cref="SalespersonId"/>: مندوب الـ ERP لحساب مندوب المبيعات (D1)؛ فرعه يتبعه (D2).</summary>
public sealed record UpdateUserAccessRequest(
    IReadOnlyList<string> Roles, ScopeLevel ScopeLevel, Guid? BranchId, Guid? TeamId, Guid? WarehouseId, Guid? SalespersonId = null);

public sealed record SalespersonListRequest(
    int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null, bool? Linked = null, bool? IsActive = null);

public sealed record SetActiveRequest(bool IsActive);

public sealed record ResetPasswordRequest(string TemporaryPassword);

/// <summary>منح صلاحية إضافية: الصلاحية، وسببها (إلزامي)، ونهاية مدتها (UTC، اختيارية).</summary>
public sealed record GrantPermissionRequest(string Permission, string Reason, DateTime? ExpiresAtUtc);

public sealed record RevokePermissionGrantRequest(string Reason);

public sealed record PermissionGrantListRequest(
    int Page = 1, int PageSize = PageRequest.DefaultPageSize, Guid? UserId = null, string? Status = null);

public sealed record SetDeviceStatusRequest(bool IsApproved, bool IsBlocked);

/// <summary>
/// إدارة المستخدمين والأجهزة تحت <c>/api/v1/identity</c> (لمسؤول النظام)، وعرض الأدوار بصلاحياتها الأساسية الثابتة،
/// والصلاحيات الإضافية للموظفين (لمسؤول النظام والمدير العام، ADR-0006).
/// </summary>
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
                (await handler.Handle(new UpdateUserAccessCommand(id, r.Roles, r.ScopeLevel, r.BranchId, r.TeamId, r.WarehouseId, r.SalespersonId), ct)).ToNoContent())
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

        // ---------- مندوبو المبيعات من الـ ERP (الوحدة 2، D1) ----------
        identity.MapGet("salespersons", async ([AsParameters] SalespersonListRequest r, IQueryHandler<GetSalespersonsQuery, PagedResult<SalespersonItem>> handler, CancellationToken ct) =>
                (await handler.Handle(new GetSalespersonsQuery(new PageRequest(r.Page, r.PageSize, r.Search), r.Linked, r.IsActive), ct)).ToOk())
            .RequirePermission(Permissions.Identity.UsersRead)
            .WithTags("Identity - Users")
            .WithName("GetSalespersons")
            .WithSummary("مندوبو المبيعات من الـ ERP وحساباتهم (linked=false للمتاحين لحساب جديد)");

        // ---------- الأدوار والصلاحيات ----------
        var roles = identity.MapGroup("roles").WithTags("Identity - Roles");

        roles.MapGet("", async (IQueryHandler<GetRolesQuery, IReadOnlyList<RoleResponse>> handler, CancellationToken ct) =>
                (await handler.Handle(new GetRolesQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Identity.UsersRead)
            .WithName("GetRoles")
            .WithSummary("الأدوار وصلاحياتها الأساسية (ثابتة بالكود، للعرض فقط)");

        // ---------- الصلاحيات الإضافية للموظفين ----------
        var grants = identity.MapGroup("").WithTags("Identity - Permission grants");

        grants.MapGet("users/{id:guid}/permissions", async (Guid id, IQueryHandler<GetUserPermissionsQuery, UserPermissionsResponse> handler, CancellationToken ct) =>
                (await handler.Handle(new GetUserPermissionsQuery(id), ct)).ToOk())
            .RequirePermission(Permissions.Identity.UsersRead)
            .WithName("GetUserPermissions")
            .WithSummary("صلاحيات الموظف: الأساسية من وظيفته، والإضافية السارية، والفعلية، وما يجوز منحه له");

        grants.MapPost("users/{id:guid}/permission-grants", async (Guid id, GrantPermissionRequest r, ICommandHandler<GrantPermissionCommand, Guid> handler, CancellationToken ct) =>
                (await handler.Handle(new GrantPermissionCommand(id, r.Permission, r.Reason, r.ExpiresAtUtc), ct))
                    .ToCreated(grantId => $"/api/v1/identity/permission-grants/{grantId}"))
            .RequirePermission(Permissions.Identity.PermissionsGrant)
            .WithName("GrantPermission")
            .WithSummary("منح الموظف صلاحية إضافية بسبب ومدة اختيارية (يسري فوراً)")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status409Conflict);

        grants.MapGet("permission-grants", async ([AsParameters] PermissionGrantListRequest r, IQueryHandler<GetPermissionGrantsQuery, PagedResult<PermissionGrantItem>> handler, CancellationToken ct) =>
                (await handler.Handle(new GetPermissionGrantsQuery(new PageRequest(r.Page, r.PageSize), r.UserId, r.Status), ct)).ToOk())
            .RequirePermission(Permissions.Identity.UsersRead)
            .WithName("GetPermissionGrants")
            .WithSummary("سجل الصلاحيات الإضافية في الشركة (بالموظف أو بالحالة)");

        grants.MapPost("permission-grants/{id:guid}/revoke", async (Guid id, RevokePermissionGrantRequest r, ICommandHandler<RevokePermissionGrantCommand> handler, CancellationToken ct) =>
                (await handler.Handle(new RevokePermissionGrantCommand(id, r.Reason), ct)).ToNoContent())
            .RequirePermission(Permissions.Identity.PermissionsGrant)
            .WithName("RevokePermissionGrant")
            .WithSummary("سحب صلاحية إضافية بسبب (يسري فوراً)")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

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
