using SmartRep.SharedKernel.Domain;

namespace SmartRep.SharedKernel.Contracts;

/// <summary>نوع التغيير في الفريق: نقل مندوب بين الفرق، أو تكليف مشرف بقيادة فريق.</summary>
public static class StaffingKinds
{
    public const string Rep = "Rep";
    public const string Supervisor = "Supervisor";
}

/// <summary>
/// تغيّر فريق مستخدم (UC: توزيع المناديب على المشرفين). تملك وحدة الهوية العضوية (فهي نطاق البيانات في التوكن)،
/// وتستمع بقية الوحدات لتلحق بها: العملاء ينتقلون مع مندوبهم لفريقه الجديد، وخطط السير والأهداف المفتوحة كذلك،
/// ويُحدَّث مشرف الفريق في الهيكل التنظيمي. المستندات المرحّلة تبقى منسوبة لفريقها وقت العملية (أثر تاريخي صحيح).
/// </summary>
public sealed record TeamMembershipChangedEvent(
    Guid CompanyId,
    Guid BranchId,
    Guid UserId,
    string UserName,
    string Kind,
    Guid? FromTeamId,
    Guid? ToTeamId,
    DateOnly EffectiveDate) : DomainEvent;
