using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Governance.Application.Approvals;

/// <summary>
/// صلاحية المستخدم على طلب بعينه: أعلى مستوى من أدواره يغطي نطاق الطلب.
/// المشرف لفريقه، ومدير المبيعات لفرعه، والمدير المالي/العام للشركة.
/// </summary>
public static class ApprovalAuthority
{
    public static int LevelOf(IEnumerable<string> roles)
    {
        var set = roles.ToHashSet(StringComparer.Ordinal);
        return set.Contains(Roles.FinanceManager) || set.Contains(Roles.GeneralManager) ? ApprovalLevels.Executive
            : set.Contains(Roles.SalesManager) ? ApprovalLevels.SalesManager
            : set.Contains(Roles.FieldSupervisor) ? ApprovalLevels.Supervisor
            : 0;
    }

    public static int For(IReadOnlyCollection<string> roles, Guid? companyId, Guid? branchId, Guid? teamId, ApprovalRequest request)
    {
        if (companyId != request.CompanyId)
        {
            return 0;
        }

        if (roles.Contains(Roles.FinanceManager) || roles.Contains(Roles.GeneralManager))
        {
            return ApprovalLevels.Executive;
        }

        if (roles.Contains(Roles.SalesManager) && branchId == request.BranchId)
        {
            return ApprovalLevels.SalesManager;
        }

        if (roles.Contains(Roles.FieldSupervisor) && branchId == request.BranchId && (request.TeamId is null || teamId == request.TeamId))
        {
            return ApprovalLevels.Supervisor;
        }

        return 0;
    }

    /// <summary>صلاحيات القرار في هذا النوع: البت في الاعتمادات، وصلاحية النوع إن وُجدت (فروق الإغلاق).</summary>
    public static bool Permitted(Func<string, bool> has, string type) =>
        has(Permissions.Governance.ApprovalsDecide) && (DecisionPermission(type) is not { } extra || has(extra));

    /// <summary>
    /// صلاحية إضافية يشترطها القرار في نوع بعينه فوق «البت في طلبات الاعتماد»:
    /// فروق الإغلاق اليومي نقد في يد المندوب، فيعتمدها من مُنح «اعتماد فروق الإغلاق» وحده؛ والتوصيات لمن مُنح البت فيها؛
    /// وفروق استلام التحويل لمن مُنح «اعتماد تسوية فروق الاستلام» (D5.8: مدير المبيعات والمدير العام، والمشرف بتفويض).
    /// </summary>
    public static string? DecisionPermission(string type) => type switch
    {
        ApprovalTypes.DailyClosing => Permissions.Field.ClosingApprove,
        ApprovalTypes.Recommendation => Permissions.Profitability.RecommendationsDecide,
        ApprovalTypes.TransferVariance => Permissions.Inventory.VarianceApprove,
        _ => null,
    };

    /// <summary>
    /// هل يملك هذا المستخدم (من الدليل) صلاحية مستوى معيّن على الطلب؟ لتحديد من يُشعَر، ومن أين يبدأ الطلب.
    /// أطراف الواقعة لا يغطّون شيئاً منها (D5.8).
    /// </summary>
    public static bool Covers(DirectoryUser user, int level, ApprovalRequest request) =>
        user.IsActive && !request.IsParty(user.Id) && Permitted(user.Has, request.Type) && level switch
    {
        ApprovalLevels.Executive => user.Roles.Contains(Roles.FinanceManager) || user.Roles.Contains(Roles.GeneralManager),
        ApprovalLevels.SalesManager => user.Roles.Contains(Roles.SalesManager) && user.BranchId == request.BranchId,
        _ => user.Roles.Contains(Roles.FieldSupervisor) && user.BranchId == request.BranchId && (request.TeamId is null || user.TeamId == request.TeamId),
    };
}
