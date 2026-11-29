using Microsoft.AspNetCore.Identity;
using SmartRep.SharedKernel.Domain;

namespace SmartRep.Identity.Domain.Users;

/// <summary>
/// مستخدم النظام. يرث من IdentityUser فيحصل على: تجزئة كلمة المرور، قفل الحساب بعد المحاولات الفاشلة،
/// وبصمة الأمان (SecurityStamp) التي تتغير عند أي تغيير أمني فتُبطل التوكنات القديمة.
/// ونضيف عليه: الاسم، الحالة، ونطاق البيانات (FR-36) المرتبط بالمستخدم لا بالدور.
/// </summary>
public sealed class AppUser : IdentityUser<Guid>, IAuditable
{
    /// <summary>الاسم الكامل للمستخدم.</summary>
    public string FullName { get; set; } = null!;

    /// <summary>الحساب الموقوف لا يستطيع الدخول ولا تجديد توكنه (FR-34: التحقق من حالة الحساب).</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>مستوى النطاق (يُخزَّن كرقم من ScopeLevel في طبقة التطبيق).</summary>
    public int ScopeLevel { get; set; }

    public Guid? CompanyId { get; set; }

    public Guid? BranchId { get; set; }

    public Guid? TeamId { get; set; }

    public Guid? WarehouseId { get; set; }

    /// <summary>إجبار المستخدم على تغيير كلمة المرور في أول دخول (للحسابات التي ينشئها المسؤول).</summary>
    public bool MustChangePassword { get; set; }

    /// <summary>وقت آخر دخول ناجح (UTC).</summary>
    public DateTime? LastLoginAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTime? ModifiedAtUtc { get; set; }

    public Guid? ModifiedBy { get; set; }

    public ICollection<AppUserRole> UserRoles { get; } = [];
}

/// <summary>
/// ربط المستخدم بالدور. نرث النوع القياسي لنضيف حقول التدقيق،
/// فيظهر في سجل التدقيق كل منح أو سحب لدور (عملية حساسة).
/// </summary>
public sealed class AppUserRole : IdentityUserRole<Guid>, IAuditable
{
    public AppUser User { get; set; } = null!;

    public AppRole Role { get; set; } = null!;

    public DateTime CreatedAtUtc { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTime? ModifiedAtUtc { get; set; }

    public Guid? ModifiedBy { get; set; }
}
