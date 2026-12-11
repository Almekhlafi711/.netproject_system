using System.Linq.Expressions;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Governance.Application.Approvals;

/// <summary>من ينظر في الطلبات: هويته ونطاقه، وأعلى مستوى اعتماد من أدواره، وأنواع لا يملك صلاحية القرار فيها.</summary>
public sealed record ApprovalViewer(Guid UserId, Guid? CompanyId, Guid? BranchId, Guid? TeamId, int Level, bool CanDecide, IReadOnlyList<string> BlockedTypes)
{
    /// <summary>الأنواع التي يشترط القرار فيها صلاحية فوق «البت في الاعتمادات» (<see cref="ApprovalAuthority.DecisionPermission"/>).</summary>
    private static readonly string[] TypesWithOwnPermission = [ApprovalTypes.DailyClosing, ApprovalTypes.Recommendation, ApprovalTypes.TransferVariance];

    public static ApprovalViewer Of(ICurrentUser user) => new(
        user.UserId, user.Scope.CompanyId, user.Scope.BranchId, user.Scope.TeamId, ApprovalAuthority.LevelOf(user.Roles),
        user.HasPermission(Permissions.Governance.ApprovalsDecide),
        TypesWithOwnPermission.Where(t => !user.HasPermission(ApprovalAuthority.DecisionPermission(t)!)).ToList());
}

/// <summary>
/// ما يراه المستخدم من الطلبات وما يقرر فيه، **شرطاً في الاستعلام** لا تصفيةً بعد التحميل: فتُعدّ الصناديق والإحصاءات في
/// القاعدة، ويُصفّى «بانتظار قراري» قبل الترقيم (قرار بوابة سبرنت 2). وهي الشروط نفسها التي يتحقق بها القرار
/// (<see cref="ApprovalAuthority.For"/> و<see cref="ApprovalAuthority.Permitted"/>)، واختبار وحدة يثبت تطابقهما.
/// </summary>
public static class ApprovalVisibility
{
    /// <summary>طلباته دائماً، وطلبات نطاق اعتماده: الفريق للمشرف، والفرع لمدير المبيعات، والشركة للإدارة العليا.</summary>
    public static Expression<Func<ApprovalRequest, bool>> Visible(ApprovalViewer v)
    {
        var (me, company, branch, team, level) = (v.UserId, v.CompanyId, v.BranchId, v.TeamId, v.Level);
        return r => r.CompanyId == company
                    && (r.RequestedById == me
                        || level == ApprovalLevels.Executive
                        || (level == ApprovalLevels.SalesManager && r.BranchId == branch)
                        || (level == ApprovalLevels.Supervisor && r.BranchId == branch && (r.TeamId == null || r.TeamId == team)));
    }

    /// <summary>
    /// ما ينتظر قراره هو: معلّق، في نطاق اعتماده، بمستوى لا يتجاوز مستواه، ليس من طلباته ولا هو طرف في واقعته (BR-02،
    /// D5.8)، ومن نوع يملك صلاحية القرار فيه.
    /// </summary>
    public static Expression<Func<ApprovalRequest, bool>> Decidable(ApprovalViewer v)
    {
        var (me, company, branch, team, level, canDecide, blocked) = (v.UserId, v.CompanyId, v.BranchId, v.TeamId, v.Level, v.CanDecide, v.BlockedTypes);
        return r => canDecide
                    && r.CompanyId == company
                    && r.Status == ApprovalStatus.Pending
                    && r.RequestedById != me
                    && !r.Parties.Any(p => p.UserId == me)
                    && r.CurrentLevel <= level
                    && (level == ApprovalLevels.Executive
                        || (level == ApprovalLevels.SalesManager && r.BranchId == branch)
                        || (level == ApprovalLevels.Supervisor && r.BranchId == branch && (r.TeamId == null || r.TeamId == team)))
                    && !blocked.Contains(r.Type);
    }
}
