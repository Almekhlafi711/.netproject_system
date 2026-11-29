using Microsoft.AspNetCore.Identity;
using SmartRep.SharedKernel.Domain;

namespace SmartRep.Identity.Domain.Users;

/// <summary>
/// الدور الوظيفي. صلاحياته تُخزَّن كـ Claims من نوع «perm» في جدول RoleClaims.
/// </summary>
public sealed class AppRole : IdentityRole<Guid>, IAuditable
{
    /// <summary>اسم الدور بالعربية كما يظهر في الواجهة.</summary>
    public string ArabicName { get; set; } = null!;

    /// <summary>الأدوار الثمانية الأساسية من الوثيقة لا تُحذف (يمكن تعديل صلاحياتها فقط).</summary>
    public bool IsSystem { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTime? ModifiedAtUtc { get; set; }

    public Guid? ModifiedBy { get; set; }

    public ICollection<AppUserRole> UserRoles { get; } = [];

    public ICollection<AppRoleClaim> Claims { get; } = [];
}

/// <summary>صلاحية ممنوحة لدور. مع حقول التدقيق لتسجيل كل تغيير في الصلاحيات (FR-37).</summary>
public sealed class AppRoleClaim : IdentityRoleClaim<Guid>, IAuditable
{
    public AppRole Role { get; set; } = null!;

    public DateTime CreatedAtUtc { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTime? ModifiedAtUtc { get; set; }

    public Guid? ModifiedBy { get; set; }
}
