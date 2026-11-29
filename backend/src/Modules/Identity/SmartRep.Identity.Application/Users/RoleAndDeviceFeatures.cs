using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Users;

// ============================================================================
// الأدوار وصلاحياتها، فهرس الصلاحيات، وإدارة أجهزة المستخدمين.
// ============================================================================

public sealed record RoleResponse(Guid Id, string Name, string ArabicName, bool IsSystem, IReadOnlyList<string> Permissions, int UsersCount);

public sealed record GetRolesQuery : IQuery<IReadOnlyList<RoleResponse>>;

internal sealed class GetRolesHandler(IIdentityDbContext db) : IQueryHandler<GetRolesQuery, IReadOnlyList<RoleResponse>>
{
    public async Task<Result<IReadOnlyList<RoleResponse>>> Handle(GetRolesQuery query, CancellationToken cancellationToken)
    {
        var roles = await db.Roles.AsNoTracking()
            .OrderBy(r => r.Name)
            .Select(r => new RoleResponse(
                r.Id,
                r.Name!,
                r.ArabicName,
                r.IsSystem,
                r.Claims.Where(c => c.ClaimType == SmartRepClaimTypes.Permission).Select(c => c.ClaimValue!).ToList(),
                r.UserRoles.Count))
            .ToListAsync(cancellationToken);
        return roles;
    }
}

/// <summary>فهرس الصلاحيات بأسمائها العربية لبناء شاشة الأدوار.</summary>
public sealed record GetPermissionCatalogQuery : IQuery<IReadOnlyList<PermissionDefinition>>;

internal sealed class GetPermissionCatalogHandler : IQueryHandler<GetPermissionCatalogQuery, IReadOnlyList<PermissionDefinition>>
{
    public Task<Result<IReadOnlyList<PermissionDefinition>>> Handle(GetPermissionCatalogQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success(Permissions.All));
}

// ---------------------------------------------------------------------------

public sealed record UpdateRolePermissionsCommand(Guid RoleId, IReadOnlyList<string> Permissions) : ICommand;

internal sealed class UpdateRolePermissionsHandler(IIdentityDbContext db, ISecurityStampCache stampCache, ISessionSignal sessions)
    : ICommandHandler<UpdateRolePermissionsCommand>
{
    public async Task<Result> Handle(UpdateRolePermissionsCommand command, CancellationToken cancellationToken)
    {
        var role = await db.Roles.Include(r => r.Claims).FirstOrDefaultAsync(r => r.Id == command.RoleId, cancellationToken);
        if (role is null)
        {
            return Result.Failure(IdentityErrors.RoleNotFound);
        }

        var known = Permissions.All.Select(p => p.Code).ToHashSet(StringComparer.Ordinal);
        var unknown = command.Permissions.FirstOrDefault(p => !known.Contains(p));
        if (unknown is not null)
        {
            return Result.Failure(Error.Validation("Identity.UnknownPermission", $"صلاحية غير معروفة: {unknown}"));
        }

        var guard = AccessPolicyGuard.Validate([role.Name!], command.Permissions);
        if (guard.IsFailure)
        {
            return guard;
        }

        // نحذف ما أُزيل ونضيف الجديد فقط (بدل حذف الكل وإعادة إضافته) ليبقى سجل التدقيق دقيقاً
        var target = command.Permissions.ToHashSet(StringComparer.Ordinal);
        var current = role.Claims.Where(c => c.ClaimType == SmartRepClaimTypes.Permission).ToList();

        foreach (var removed in current.Where(c => !target.Contains(c.ClaimValue!)))
        {
            db.RoleClaims.Remove(removed);
        }

        foreach (var added in target.Except(current.Select(c => c.ClaimValue!)))
        {
            db.RoleClaims.Add(new AppRoleClaim { RoleId = role.Id, ClaimType = SmartRepClaimTypes.Permission, ClaimValue = added });
        }

        await db.SaveChangesAsync(cancellationToken);

        // المنح والسحب يسريان فوراً: بصمة جديدة لكل أعضاء الدور (يُرفض التوكن القديم في الخادم)،
        // وإشارة لحظية لمتصفحاتهم المفتوحة فتتجدد جلساتهم وتتحدث القوائم والأزرار دون إعادة دخول
        // البصمة تُولَّد لكل عضو في الذاكرة (SQL لا يترجم Guid.NewGuid().ToString)، والأعضاء عشرات لا آلاف
        var members = await db.Users.Where(u => u.UserRoles.Any(ur => ur.RoleId == role.Id)).ToListAsync(cancellationToken);
        members.ForEach(m => m.SecurityStamp = Guid.NewGuid().ToString("N"));
        await db.SaveChangesAsync(cancellationToken);
        var memberIds = members.Select(m => m.Id).ToList();
        foreach (var memberId in memberIds)
        {
            await stampCache.InvalidateAsync(memberId, cancellationToken);
        }

        await sessions.SessionChangedAsync(memberIds, "permissions", cancellationToken);
        return Result.Success();
    }
}

// ---------------------------------------------------------------------------

public sealed record DeviceResponse(
    Guid Id, string DeviceId, string? DeviceName, string Platform, bool IsApproved, bool IsBlocked, DateTime FirstSeenUtc, DateTime LastSeenUtc);

public sealed record GetUserDevicesQuery(Guid UserId) : IQuery<IReadOnlyList<DeviceResponse>>;

internal sealed class GetUserDevicesHandler(IIdentityDbContext db, ICurrentUser currentUser)
    : IQueryHandler<GetUserDevicesQuery, IReadOnlyList<DeviceResponse>>
{
    public async Task<Result<IReadOnlyList<DeviceResponse>>> Handle(GetUserDevicesQuery query, CancellationToken cancellationToken)
    {
        var companyId = currentUser.Scope.CompanyId;
        if (!await db.Users.AnyAsync(u => u.Id == query.UserId && u.CompanyId == companyId, cancellationToken))
        {
            return IdentityErrors.UserNotFound;
        }

        var devices = await db.UserDevices.AsNoTracking()
            .Where(d => d.UserId == query.UserId)
            .OrderByDescending(d => d.LastSeenUtc)
            .Select(d => new DeviceResponse(d.Id, d.DeviceId, d.DeviceName, d.Platform, d.IsApproved, d.IsBlocked, d.FirstSeenUtc, d.LastSeenUtc))
            .ToListAsync(cancellationToken);
        return devices;
    }
}

/// <summary>اعتماد جهاز أو حظره (مثل فقدان هاتف المندوب). الحظر يُبطل جلسات الجهاز فوراً.</summary>
public sealed record SetDeviceStatusCommand(Guid UserId, Guid DeviceRecordId, bool IsApproved, bool IsBlocked) : ICommand;

internal sealed class SetDeviceStatusHandler(IIdentityDbContext db, ICurrentUser currentUser, TimeProvider timeProvider)
    : ICommandHandler<SetDeviceStatusCommand>
{
    public async Task<Result> Handle(SetDeviceStatusCommand command, CancellationToken cancellationToken)
    {
        var companyId = currentUser.Scope.CompanyId;
        if (!await db.Users.AnyAsync(u => u.Id == command.UserId && u.CompanyId == companyId, cancellationToken))
        {
            return Result.Failure(IdentityErrors.UserNotFound);
        }

        var device = await db.UserDevices
            .FirstOrDefaultAsync(d => d.Id == command.DeviceRecordId && d.UserId == command.UserId, cancellationToken);
        if (device is null)
        {
            return Result.Failure(Error.NotFound("Identity.DeviceNotFound", "الجهاز غير موجود."));
        }

        device.IsApproved = command.IsApproved;
        device.IsBlocked = command.IsBlocked;

        if (command.IsBlocked)
        {
            var now = timeProvider.GetUtcNow().UtcDateTime;
            var tokens = await db.RefreshTokens
                .Where(t => t.UserId == command.UserId && t.DeviceId == device.DeviceId && t.RevokedAtUtc == null)
                .ToListAsync(cancellationToken);
            foreach (var token in tokens)
            {
                token.Revoke(now, "device-blocked");
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
