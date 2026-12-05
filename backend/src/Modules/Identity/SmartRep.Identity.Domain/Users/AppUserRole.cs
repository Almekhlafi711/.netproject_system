using Microsoft.AspNetCore.Identity;
using SmartRep.SharedKernel.Domain;

namespace SmartRep.Identity.Domain.Users;

/// <summary>
/// ربط المستخدم بالدور. نرث النوع القياسي لنضيف حقول التدقيق،
/// فيظهر في سجل التدقيق كل منح أو سحب لدور (عملية حساسة). ويتبع المستخدم والدور معاً، فجذره في السجل المستخدم:
/// يُسأل عنه مع أدوار المستخدم، وتُسأل صلاحيات الدور في سجل الدور.
/// </summary>
[AuditRoot(typeof(AppUser))]
public sealed class AppUserRole : IdentityUserRole<Guid>, IAuditable
{
    public AppUser User { get; set; } = null!;

    public AppRole Role { get; set; } = null!;

    public DateTime CreatedAtUtc { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTime? ModifiedAtUtc { get; set; }

    public Guid? ModifiedBy { get; set; }
}
