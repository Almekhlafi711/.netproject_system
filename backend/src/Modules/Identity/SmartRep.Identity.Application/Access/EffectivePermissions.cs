using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain.Access;

namespace SmartRep.Identity.Application.Access;

/// <summary>صلاحية إضافية سارية: رمزها ونهاية مدتها.</summary>
public sealed record ActiveGrant(Guid Id, string Permission, DateTime? ExpiresAtUtc);

/// <summary>
/// وصول المستخدم الآن: أدواره، وصلاحيات وظيفته الأساسية، وصلاحياته الإضافية السارية، والفعلية (اتحادهما).
/// </summary>
public sealed record EffectiveAccess(IReadOnlyList<string> Roles, IReadOnlyList<string> Basic, IReadOnlyList<ActiveGrant> Additional)
{
    /// <summary>الصلاحيات الفعلية: الأساسية ∪ الإضافية السارية، مرتبة وبلا تكرار.</summary>
    public IReadOnlyList<string> Permissions { get; } =
        [.. Basic.Union(Additional.Select(g => g.Permission), StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>أقرب نهاية مدة بين الصلاحيات الإضافية (فارغ إن لم تكن لأي منها نهاية).</summary>
    public DateTime? EarliestExpiryUtc => Additional.Min(g => g.ExpiresAtUtc);
}

/// <summary>
/// المصدر الوحيد لصلاحيات المستخدم الفعلية (ADR-0006)، يستخدمه إصدار التوكن، وبيانات المستخدم الحالي، ودليل المستخدمين
/// الذي تعتمد عليه بقية الوحدات، وفحص فصل المهام عند تغيير الأدوار. فلا يختلف ما يحمله التوكن عمّا تحسبه الوحدات.
///  - الأساسية: من أدوار المستخدم (جدول صلاحيات الأدوار، يطابقه الزرع مع الكود في كل تشغيل).
///  - الإضافية: الممنوحة له بعينه، السارية الآن. المنتهية مدتها تسقط في اللحظة نفسها ولو لم تسجلها المهمة الدورية بعد،
///    وما لم يعد معرّفاً في الفهرس أو صار من صلاحيات التحكم في الوصول لا يُحتسب.
/// </summary>
public sealed class EffectivePermissions(IIdentityDbContext db, TimeProvider timeProvider)
{
    public async Task<EffectiveAccess> OfUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var roles = await db.UserRoles.Where(ur => ur.UserId == userId).Select(ur => ur.Role.Name!).ToListAsync(cancellationToken);
        var basic = await BasicOfRolesAsync(roles, cancellationToken);
        var grants = await ActiveGrantsAsync([userId], cancellationToken);
        return new EffectiveAccess(roles, basic, grants.GetValueOrDefault(userId, []));
    }

    /// <summary>صلاحيات الوظيفة الأساسية لمجموعة أدوار.</summary>
    public async Task<IReadOnlyList<string>> BasicOfRolesAsync(IReadOnlyCollection<string> roles, CancellationToken cancellationToken) =>
        await db.RoleClaims
            .Where(c => roles.Contains(c.Role.Name!) && c.ClaimType == SmartRepClaimTypes.Permission)
            .Select(c => c.ClaimValue!)
            .Distinct()
            .ToListAsync(cancellationToken);

    /// <summary>الصلاحيات الإضافية السارية الآن لمجموعة مستخدمين، باستعلام واحد.</summary>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<ActiveGrant>>> ActiveGrantsAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<ActiveGrant>>();
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var rows = await db.PermissionGrants.AsNoTracking()
            .Where(g => userIds.Contains(g.UserId)
                        && g.Status == PermissionGrantStatus.Active
                        && (g.ExpiresAtUtc == null || g.ExpiresAtUtc > now))
            .Select(g => new { g.UserId, g.Id, g.Permission, g.ExpiresAtUtc })
            .ToListAsync(cancellationToken);

        return rows
            .Where(g => Permissions.IsKnown(g.Permission) && !Permissions.NonGrantable.Contains(g.Permission))
            .GroupBy(g => g.UserId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<ActiveGrant>)[.. group.Select(g => new ActiveGrant(g.Id, g.Permission, g.ExpiresAtUtc))]);
    }
}
