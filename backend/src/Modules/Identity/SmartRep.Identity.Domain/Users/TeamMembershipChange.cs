using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Identity.Domain.Users;

/// <summary>
/// سجل تغيّر فريق مستخدم: من نقل المندوب أو كلّف المشرف، ومتى، ومن أي فريق إلى أيّ فريق.
/// يُضاف ولا يُعدَّل (أثر تدقيقي)، ويرفع حدث التكامل الذي تلحق به بقية الوحدات عبر الـ Outbox
/// في معاملة الحفظ نفسها، فلا يضيع التغيير ولا يُطبَّق نصفه.
/// </summary>
[NotAudited("تاريخ عضوية الفرق سجل بذاته للإضافة فقط: من نُقل إلى أي فريق ومتى ومن نقله")]
public sealed class TeamMembershipChange : Entity
{
    private TeamMembershipChange(Guid id)
        : base(id)
    {
    }

    private TeamMembershipChange()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid UserId { get; private set; }

    public string UserName { get; private set; } = null!;

    /// <summary><see cref="StaffingKinds"/>: مندوب أو مشرف.</summary>
    public string Kind { get; private set; } = null!;

    /// <summary>الفريق السابق (فارغ إن لم يكن في فريق).</summary>
    public Guid? FromTeamId { get; private set; }

    /// <summary>الفريق الجديد (فارغ عند الإخراج من الفريق).</summary>
    public Guid? ToTeamId { get; private set; }

    /// <summary>المستخدم الذي نفّذ النقل.</summary>
    public Guid ChangedById { get; private set; }

    /// <summary>اسم من نفّذ النقل.</summary>
    public string ChangedByName { get; private set; } = null!;

    public string? Reason { get; private set; }

    public DateTime AtUtc { get; private set; }

    public static TeamMembershipChange Record(
        Guid companyId, Guid branchId, Guid userId, string userName, string kind, Guid? fromTeamId, Guid? toTeamId,
        Guid changedById, string changedByName, string? reason, DateTime nowUtc)
    {
        var change = new TeamMembershipChange(SequentialGuid.New())
        {
            CompanyId = companyId,
            BranchId = branchId,
            UserId = userId,
            UserName = userName,
            Kind = kind,
            FromTeamId = fromTeamId,
            ToTeamId = toTeamId,
            ChangedById = changedById,
            ChangedByName = changedByName,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            AtUtc = nowUtc,
        };
        change.Raise(new TeamMembershipChangedEvent(
            companyId, branchId, userId, userName, kind, fromTeamId, toTeamId, DateOnly.FromDateTime(nowUtc.AddHours(3))));
        return change;
    }
}
