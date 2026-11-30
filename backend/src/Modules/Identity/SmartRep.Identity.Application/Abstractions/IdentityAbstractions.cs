using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Identity.Domain.Access;
using SmartRep.Identity.Domain.Devices;
using SmartRep.Identity.Domain.Salespersons;
using SmartRep.Identity.Domain.Tokens;
using SmartRep.Identity.Domain.Users;

namespace SmartRep.Identity.Application.Abstractions;

/// <summary>جداول وحدة الهوية التي تحتاجها حالات الاستخدام.</summary>
public interface IIdentityDbContext : IUnitOfWork
{
    DbSet<AppUser> Users { get; }

    DbSet<AppRole> Roles { get; }

    DbSet<AppUserRole> UserRoles { get; }

    DbSet<AppRoleClaim> RoleClaims { get; }

    DbSet<RefreshToken> RefreshTokens { get; }

    DbSet<UserDevice> UserDevices { get; }

    /// <summary>سجل تغيّر فرق المستخدمين (نقل المناديب وتكليف المشرفين).</summary>
    DbSet<TeamMembershipChange> TeamChanges { get; }

    /// <summary>الصلاحيات الإضافية الممنوحة للموظفين فوق صلاحيات وظائفهم (ADR-0006).</summary>
    DbSet<PermissionGrant> PermissionGrants { get; }

    /// <summary>مندوبو المبيعات من الـ ERP، وربط كل منهم بحساب دخول (ADR-0007، الوحدة 2).</summary>
    DbSet<Salesperson> Salespersons { get; }
}

/// <summary>توكن وصول موقَّع مع وقت انتهائه.</summary>
public sealed record AccessToken(string Token, DateTime ExpiresAtUtc);

/// <summary>
/// إصدار التوكنات. التنفيذ (JWT موقَّع بمفتاح سري) في البنية التحتية،
/// وطبقة التطبيق لا تعرف خوارزمية التوقيع ولا مكان المفتاح.
/// </summary>
public interface ITokenService
{
    AccessToken CreateAccessToken(
        AppUser user,
        IReadOnlyCollection<string> roles,
        IReadOnlyCollection<string> permissions,
        string deviceId,
        TimeSpan lifetime,
        DateTime? permissionsUntilUtc);

    /// <summary>توكن تجديد عشوائي قوي التشفير (64 بايت من مولّد آمن).</summary>
    string CreateRefreshToken();

    /// <summary>تجزئة SHA-256 للتوكن، وهي وحدها ما يُخزَّن في القاعدة.</summary>
    string HashToken(string token);
}

/// <summary>
/// إبطال النسخة المخزنة مؤقتاً من بصمة أمان المستخدم، فتُرفض توكناته القديمة فوراً
/// بعد تغيير دوره أو نطاقه أو حالته (NFR-05).
/// </summary>
public interface ISecurityStampCache
{
    Task InvalidateAsync(Guid userId, CancellationToken cancellationToken);
}
