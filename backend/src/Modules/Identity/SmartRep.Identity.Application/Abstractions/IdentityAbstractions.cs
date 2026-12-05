using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Auditing;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Identity.Domain.Access;
using SmartRep.Identity.Domain.Devices;
using SmartRep.Identity.Domain.SignIns;
using SmartRep.Identity.Domain.Tokens;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Results;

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

    /// <summary>سجل محاولات الدخول بنتائجها (للإضافة فقط، UC-01).</summary>
    DbSet<SignInEvent> SignInEvents { get; }

    /// <summary>سجل التدقيق: لسطر صريح يكتبه حذف جماعي مباشر في معاملته (F3.12)؛ ما يحفظه السياق يدققه المعترض.</summary>
    DbSet<AuditEntry> AuditEntries { get; }

    /// <summary>
    /// ينفذ العمل في معاملة واحدة داخل استراتيجية إعادة المحاولة: يُثبَّت إن نجح، ويُلغى كله إن فشل أو رمى استثناءً، فلا
    /// يبقى نصفه (مثل مستخدم بلا أدوار). يبدأ بمتتبع تغييرات فارغ، فيحمّل العمل ما يعدّله بنفسه، وقد يُعاد تنفيذه كاملاً.
    /// </summary>
    Task<TResult> InTransactionAsync<TResult>(Func<Task<TResult>> work, CancellationToken cancellationToken)
        where TResult : Result;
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
/// إبطال النسخة المخزنة مؤقتاً من حالة جلسات المستخدم (بصمة الأمان وأجهزته المحظورة)، فيسري أي تغيير أمني من الطلب
/// التالي: تغيير الدور أو النطاق أو الحالة أو كلمة المرور يرفض توكناته القديمة، وإعادة التفعيل وفك حظر جهاز تقبل
/// الجديدة، وحظر جهاز يرفض توكنه القائم (NFR-05).
/// </summary>
public interface ISecurityStampCache
{
    Task InvalidateAsync(Guid userId, CancellationToken cancellationToken);
}
