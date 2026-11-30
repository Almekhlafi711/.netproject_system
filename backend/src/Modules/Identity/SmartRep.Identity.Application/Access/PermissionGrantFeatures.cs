using System.Runtime.ExceptionServices;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Application.Users;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Access;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Access;

// ============================================================================
// الصلاحيات الإضافية (ADR-0006): صلاحيات الوظيفة الأساسية ثابتة بالكود، وما يحتاجه موظف بعينه فوقها يمنحه له
// مسؤول النظام أو المدير العام بسبب ومدة اختيارية، ويسحبه أيٌّ منهما. المنح والسحب يسريان فوراً: بصمة أمان جديدة
// تُبطل توكنات الموظف الحالية، وإشارة لحظية لمتصفحه فيجدد جلسته وتتحدث قوائمه دون إعادة دخول.
// ============================================================================

/// <summary>صلاحية إضافية كما تُعرض: من مُنحها، وماذا، ولماذا، ومن منحها، وحالتها الآن.</summary>
public sealed record PermissionGrantItem(
    Guid Id,
    Guid UserId,
    string UserName,
    string FullName,
    string Permission,
    string PermissionName,
    string Reason,
    Guid GrantedById,
    string GrantedByName,
    DateTime GrantedAtUtc,
    DateTime? ExpiresAtUtc,
    string Status,
    DateTime? EndedAtUtc,
    string? RevokedByName,
    string? RevokeReason);

/// <summary>
/// صلاحيات موظف مفصّلة: الأساسية من وظيفته، والإضافية السارية، والفعلية (اتحادهما)،
/// وما يجوز للمستخدم الحالي أن يمنحه له الآن (بعد القيود كلها).
/// </summary>
public sealed record UserPermissionsResponse(
    Guid UserId,
    string UserName,
    string FullName,
    bool IsActive,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Basic,
    IReadOnlyList<PermissionGrantItem> Additional,
    IReadOnlyList<string> Effective,
    IReadOnlyList<string> Grantable);

internal static class PermissionNames
{
    private static readonly Dictionary<string, string> Names = Permissions.All.ToDictionary(p => p.Code, p => p.ArabicName, StringComparer.Ordinal);

    public static string Of(string code) => Names.GetValueOrDefault(code, code);
}

// ---------------------------------------------------------------------------

public sealed record GrantPermissionCommand(Guid UserId, string Permission, string Reason, DateTime? ExpiresAtUtc) : ICommand<Guid>;

internal sealed class GrantPermissionValidator : AbstractValidator<GrantPermissionCommand>
{
    public GrantPermissionValidator()
    {
        RuleFor(c => c.Permission).NotEmpty().WithMessage("الصلاحية مطلوبة.").MaximumLength(PermissionGrant.PermissionMaxLength);
        RuleFor(c => c.Reason).NotEmpty().WithMessage("سبب المنح مطلوب.")
            .Must(r => r.Trim().Length is >= PermissionGrant.ReasonMinLength and <= PermissionGrant.ReasonMaxLength)
            .WithMessage($"سبب المنح من {PermissionGrant.ReasonMinLength} إلى {PermissionGrant.ReasonMaxLength} حرف.");
    }
}

internal sealed class GrantPermissionHandler(
    IIdentityDbContext db,
    ICurrentUser currentUser,
    EffectivePermissions effective,
    ISecurityStampCache stampCache,
    ISessionSignal sessions,
    TimeProvider timeProvider) : ICommandHandler<GrantPermissionCommand, Guid>
{
    public async Task<Result<Guid>> Handle(GrantPermissionCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Scope.CompanyId is not { } companyId)
        {
            return IdentityErrors.UserNotFound;
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == command.UserId && u.CompanyId == companyId, cancellationToken);
        if (user is null)
        {
            return IdentityErrors.UserNotFound;
        }

        if (!user.IsActive)
        {
            return IdentityErrors.GranteeInactive;
        }

        var permission = command.Permission.Trim();
        var access = await effective.OfUserAsync(user.Id, cancellationToken);
        var guard = AccessPolicyGuard.ValidateGrant(
            currentUser.UserId, user.Id, access.Roles, access.Basic, [.. access.Additional.Select(g => g.Permission)], permission);
        if (guard.IsFailure)
        {
            return guard.Error;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var issued = PermissionGrant.Issue(
            companyId, user.Id, permission, command.Reason, command.ExpiresAtUtc,
            currentUser.UserId, currentUser.FullName ?? currentUser.UserName ?? "—", now);
        if (issued.IsFailure)
        {
            return issued.Error;
        }

        // منح «سارٍ» تجاوز مدته ولم تسجله المهمة الدورية بعد: يُسجَّل منتهياً أولاً فيخلو مكانه في الفهرس الفريد
        var lapsed = await db.PermissionGrants.FirstOrDefaultAsync(
            g => g.UserId == user.Id && g.Permission == permission && g.Status == PermissionGrantStatus.Active, cancellationToken);
        if (lapsed is not null && lapsed.Expire(now))
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        db.PermissionGrants.Add(issued.Value);
        user.SecurityStamp = Guid.NewGuid().ToString("N");

        // مانحان معاً للصلاحية نفسها: الفهرس الفريد على المنح السارية يرفض الثاني
        DbUpdateException? failure = null;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            failure = exception;
        }

        if (failure is not null)
        {
            if (await db.PermissionGrants.AsNoTracking().AnyAsync(
                    g => g.UserId == user.Id && g.Permission == permission && g.Status == PermissionGrantStatus.Active, cancellationToken))
            {
                return IdentityErrors.AlreadyGranted(permission);
            }

            ExceptionDispatchInfo.Throw(failure);
        }

        await SessionChange.NotifyAsync(stampCache, sessions, user.Id, cancellationToken);
        return issued.Value.Id;
    }
}

// ---------------------------------------------------------------------------

public sealed record RevokePermissionGrantCommand(Guid GrantId, string Reason) : ICommand;

internal sealed class RevokePermissionGrantValidator : AbstractValidator<RevokePermissionGrantCommand>
{
    public RevokePermissionGrantValidator() =>
        RuleFor(c => c.Reason).NotEmpty().WithMessage("سبب السحب مطلوب.")
            .Must(r => r.Trim().Length is >= PermissionGrant.ReasonMinLength and <= PermissionGrant.ReasonMaxLength)
            .WithMessage($"سبب السحب من {PermissionGrant.ReasonMinLength} إلى {PermissionGrant.ReasonMaxLength} حرف.");
}

internal sealed class RevokePermissionGrantHandler(
    IIdentityDbContext db,
    ICurrentUser currentUser,
    ISecurityStampCache stampCache,
    ISessionSignal sessions,
    TimeProvider timeProvider) : ICommandHandler<RevokePermissionGrantCommand>
{
    public async Task<Result> Handle(RevokePermissionGrantCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Scope.CompanyId is not { } companyId)
        {
            return Result.Failure(IdentityErrors.GrantNotFound);
        }

        var grant = await db.PermissionGrants.FirstOrDefaultAsync(g => g.Id == command.GrantId && g.CompanyId == companyId, cancellationToken);
        if (grant is null)
        {
            return Result.Failure(IdentityErrors.GrantNotFound);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var revoked = grant.Revoke(currentUser.UserId, currentUser.FullName ?? currentUser.UserName ?? "—", command.Reason, now);
        if (revoked.IsFailure)
        {
            return revoked;
        }

        var user = await db.Users.FirstAsync(u => u.Id == grant.UserId, cancellationToken);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync(cancellationToken);

        await SessionChange.NotifyAsync(stampCache, sessions, user.Id, cancellationToken);
        return Result.Success();
    }
}

internal static class SessionChange
{
    /// <summary>التوكن القائم يُرفض في الطلب التالي، والمتصفح المفتوح يجدد جلسته فوراً بالصلاحيات الجديدة.</summary>
    public static async Task NotifyAsync(ISecurityStampCache stampCache, ISessionSignal sessions, Guid userId, CancellationToken cancellationToken)
    {
        await stampCache.InvalidateAsync(userId, cancellationToken);
        await sessions.SessionChangedAsync([userId], "permissions", cancellationToken);
    }
}

// ---------------------------------------------------------------------------

public sealed record GetUserPermissionsQuery(Guid UserId) : IQuery<UserPermissionsResponse>;

internal sealed class GetUserPermissionsHandler(
    IIdentityDbContext db, ICurrentUser currentUser, EffectivePermissions effective, TimeProvider timeProvider)
    : IQueryHandler<GetUserPermissionsQuery, UserPermissionsResponse>
{
    public async Task<Result<UserPermissionsResponse>> Handle(GetUserPermissionsQuery query, CancellationToken cancellationToken)
    {
        var companyId = currentUser.Scope.CompanyId;
        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == query.UserId && u.CompanyId == companyId && companyId != null)
            .Select(u => new { u.Id, u.UserName, u.FullName, u.IsActive })
            .FirstOrDefaultAsync(cancellationToken);
        if (user is null)
        {
            return IdentityErrors.UserNotFound;
        }

        var access = await effective.OfUserAsync(user.Id, cancellationToken);
        var activeIds = access.Additional.Select(g => g.Id).ToList();
        var additional = await PermissionGrantList.ProjectAsync(
            db, db.PermissionGrants.Where(g => activeIds.Contains(g.Id)), timeProvider.GetUtcNow().UtcDateTime, cancellationToken);

        var activeCodes = access.Additional.Select(g => g.Permission).ToList();
        IReadOnlyList<string> grantable = !user.IsActive || !currentUser.HasPermission(Permissions.Identity.PermissionsGrant)
            ? []
            : [.. Permissions.All.Select(p => p.Code).Where(code => AccessPolicyGuard
                .ValidateGrant(currentUser.UserId, user.Id, access.Roles, access.Basic, activeCodes, code).IsSuccess)];

        return new UserPermissionsResponse(
            user.Id, user.UserName!, user.FullName, user.IsActive, access.Roles, [.. access.Basic.Order(StringComparer.Ordinal)],
            additional, access.Permissions, grantable);
    }
}

// ---------------------------------------------------------------------------

/// <summary>سجل الصلاحيات الإضافية في الشركة، بالموظف أو بالحالة (Active / Expired / Revoked).</summary>
public sealed record GetPermissionGrantsQuery(PageRequest Page, Guid? UserId, string? Status) : IQuery<PagedResult<PermissionGrantItem>>;

internal sealed class GetPermissionGrantsValidator : AbstractValidator<GetPermissionGrantsQuery>
{
    public GetPermissionGrantsValidator() =>
        RuleFor(q => q.Status)
            .Must(s => s is null || Enum.TryParse<PermissionGrantStatus>(s, ignoreCase: true, out _))
            .WithMessage("الحالة إحدى: Active أو Expired أو Revoked.");
}

internal sealed class GetPermissionGrantsHandler(IIdentityDbContext db, ICurrentUser currentUser, TimeProvider timeProvider)
    : IQueryHandler<GetPermissionGrantsQuery, PagedResult<PermissionGrantItem>>
{
    public async Task<Result<PagedResult<PermissionGrantItem>>> Handle(GetPermissionGrantsQuery query, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var companyId = currentUser.Scope.CompanyId;
        var grants = db.PermissionGrants.AsNoTracking().Where(g => g.CompanyId == companyId && companyId != null);

        if (query.UserId is { } userId)
        {
            grants = grants.Where(g => g.UserId == userId);
        }

        // الحالة كما هي الآن: السارية المتجاوزة لمدتها منتهية ولو لم تسجلها المهمة الدورية بعد
        grants = Enum.TryParse<PermissionGrantStatus>(query.Status, ignoreCase: true, out var status) ? status switch
        {
            PermissionGrantStatus.Active => grants.Where(g =>
                g.Status == PermissionGrantStatus.Active && (g.ExpiresAtUtc == null || g.ExpiresAtUtc > now)),
            PermissionGrantStatus.Expired => grants.Where(g =>
                g.Status == PermissionGrantStatus.Expired || (g.Status == PermissionGrantStatus.Active && g.ExpiresAtUtc <= now)),
            _ => grants.Where(g => g.Status == status),
        } : grants;

        var total = await grants.CountAsync(cancellationToken);
        var page = grants.OrderByDescending(g => g.GrantedAtUtc).ThenBy(g => g.Id).Skip(query.Page.Skip).Take(query.Page.SafePageSize);
        var items = await PermissionGrantList.ProjectAsync(db, page, now, cancellationToken);
        return new PagedResult<PermissionGrantItem>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}

internal static class PermissionGrantList
{
    public static async Task<IReadOnlyList<PermissionGrantItem>> ProjectAsync(
        IIdentityDbContext db, IQueryable<PermissionGrant> grants, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var rows = await grants
            .Join(db.Users, g => g.UserId, u => u.Id, (g, u) => new { Grant = g, u.UserName, u.FullName })
            .ToListAsync(cancellationToken);

        return
        [
            .. rows
                .OrderByDescending(r => r.Grant.GrantedAtUtc)
                .Select(r => new PermissionGrantItem(
                    r.Grant.Id, r.Grant.UserId, r.UserName!, r.FullName, r.Grant.Permission, PermissionNames.Of(r.Grant.Permission),
                    r.Grant.Reason, r.Grant.GrantedById, r.Grant.GrantedByName, r.Grant.GrantedAtUtc, r.Grant.ExpiresAtUtc,
                    r.Grant.StatusAt(nowUtc).ToString(), r.Grant.Status == PermissionGrantStatus.Active && r.Grant.ExpiresAtUtc <= nowUtc
                        ? r.Grant.ExpiresAtUtc
                        : r.Grant.EndedAtUtc,
                    r.Grant.RevokedByName, r.Grant.RevokeReason)),
        ];
    }
}

// ---------------------------------------------------------------------------

/// <summary>
/// المهمة الدورية: تسجّل المنح السارية التي تجاوزت مدتها «منتهية». ليست شرطاً لدقة الصلاحيات (الحساب يُسقطها
/// في لحظتها، والتوكن لا يتجاوز أقرب نهاية مدة)، بل لتبقى حالتها في القاعدة وسجل التدقيق مطابقة للواقع.
/// </summary>
public sealed record ExpirePermissionGrantsCommand : ICommand<int>;

internal sealed class ExpirePermissionGrantsHandler(IIdentityDbContext db, TimeProvider timeProvider)
    : ICommandHandler<ExpirePermissionGrantsCommand, int>
{
    private const int BatchSize = 500;

    public async Task<Result<int>> Handle(ExpirePermissionGrantsCommand command, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var total = 0;
        while (true)
        {
            var due = await db.PermissionGrants
                .Where(g => g.Status == PermissionGrantStatus.Active && g.ExpiresAtUtc != null && g.ExpiresAtUtc <= now)
                .OrderBy(g => g.ExpiresAtUtc)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);
            if (due.Count == 0)
            {
                return total;
            }

            total += due.Count(g => g.Expire(now));
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
