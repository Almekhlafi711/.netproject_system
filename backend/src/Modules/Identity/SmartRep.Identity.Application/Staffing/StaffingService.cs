using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Staffing;

// توزيع المناديب على الفرق وتكليف المشرفين (FR-01: «إسناد المشرفين»).
// مدير المبيعات يقرر من يعمل تحت إشراف من في فرعه. العضوية تُحفظ هنا (فهي نطاق البيانات في التوكن)،
// وكل تغيير يُسجَّل ويُنشر حدثاً تلحق به الوحدات الأخرى (العملاء والخطط والأهداف والاعتمادات المعلّقة
// والهيكل التنظيمي)، وتُجدَّد جلسة المعني فوراً فيرى المشرف الجديد فريقه دون إعادة دخول.

/// <summary>
/// المكان الوحيد الذي يتغير فيه فريق مستخدم (من شاشة التوزيع أو من تعديل المسؤول لنطاق المستخدم)،
/// فلا يتغير فريق دون سجل وحدث، ولا يتأخر نطاق التوكن عن الحقيقة.
/// </summary>
public sealed class StaffingService(IIdentityDbContext db, ICurrentUser actor, TimeProvider time)
{
    /// <summary>يسجّل التغيير ويحدّث الفريق (الحفظ وتجديد البصمة على المستدعي). يعيد false إن لم يتغير شيء.</summary>
    public bool ChangeTeam(AppUser user, Guid? toTeamId, string kind, string? reason)
    {
        if (user.TeamId == toTeamId)
        {
            return false;
        }

        db.TeamChanges.Add(TeamMembershipChange.Record(
            user.CompanyId ?? Guid.Empty, user.BranchId ?? Guid.Empty, user.Id, user.FullName, kind, user.TeamId, toTeamId,
            actor.UserId, actor.FullName ?? actor.UserName ?? "—", reason, time.GetUtcNow().UtcDateTime));
        user.TeamId = toTeamId;
        return true;
    }

    /// <summary>
    /// تغيير يجريه النظام لا مستخدم (المزامنة من الـ ERP في الخلفية بلا مستخدم مسجّل): يُسجَّل باسم المصدر نفسه.
    /// </summary>
    public bool ChangeTeamBySystem(AppUser user, Guid? toTeamId, string kind, string actorName, string? reason)
    {
        if (user.TeamId == toTeamId)
        {
            return false;
        }

        db.TeamChanges.Add(TeamMembershipChange.Record(
            user.CompanyId ?? Guid.Empty, user.BranchId ?? Guid.Empty, user.Id, user.FullName, kind, user.TeamId, toTeamId,
            Guid.Empty, actorName, reason, time.GetUtcNow().UtcDateTime));
        user.TeamId = toTeamId;
        return true;
    }

    /// <summary>نوع العضوية من أدوار المستخدم: المشرف يقود فريقاً، والمندوب عضو فيه.</summary>
    public static string KindOf(IEnumerable<string> roles) => roles.Contains(Roles.FieldSupervisor) ? StaffingKinds.Supervisor : StaffingKinds.Rep;
}

/// <summary>هل يغطي نطاق المستخدم الحالي هذا الفرع؟ (الإدارة الشركة كلها، ومدير المبيعات فرعه).</summary>
internal static class StaffingScope
{
    public static Result<Guid> Branch(ICurrentUser user, Guid? requested)
    {
        var scope = user.Scope;
        var branchId = requested ?? scope.BranchId;
        if (branchId is null)
        {
            return IdentityErrors.BranchOutOfScope;
        }

        return scope.Level == ScopeLevel.Company || (scope.Level == ScopeLevel.Branch && scope.BranchId == branchId)
            ? branchId.Value
            : IdentityErrors.BranchOutOfScope;
    }
}
