using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Users;

// ============================================================================
// الأدوار وصلاحياتها الأساسية (للعرض فقط: ثابتة بالكود، ADR-0006)، فهرس الصلاحيات، وإدارة أجهزة المستخدمين.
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

/// <summary>
/// اعتماد جهاز أو حظره (مثل فقدان هاتف المندوب). الحظر يُنهي جلسة الجهاز: لا تتجدد، ويُرفض توكن وصولها القائم من الطلب
/// التالي، وفي أسوأ الأحوال خلال دقيقتين مع أكثر من خادم (عمر الحالة المخزنة مؤقتاً)، دون حد الخمس دقائق المعتمد (F1.3).
/// </summary>
public sealed record SetDeviceStatusCommand(Guid UserId, Guid DeviceRecordId, bool IsApproved, bool IsBlocked) : ICommand;

internal sealed class SetDeviceStatusHandler(
    IIdentityDbContext db, ICurrentUser currentUser, ISecurityStampCache sessionCache, TimeProvider timeProvider)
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

        // الحظر وفكّه كلاهما يسري من الطلب التالي، لا بعد انتهاء الحالة المخزنة مؤقتاً
        await sessionCache.InvalidateAsync(command.UserId, cancellationToken);
        return Result.Success();
    }
}
