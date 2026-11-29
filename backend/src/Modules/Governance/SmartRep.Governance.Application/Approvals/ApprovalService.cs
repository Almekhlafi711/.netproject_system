using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.Governance.Domain;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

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
        has(Permissions.Governance.ApprovalsDecide) && (ApprovalTypes.DecisionPermission(type) is not { } extra || has(extra));

    /// <summary>هل يملك هذا المستخدم (من الدليل) صلاحية مستوى معيّن على الطلب؟ لتحديد من يُشعَر.</summary>
    public static bool Covers(DirectoryUser user, int level, ApprovalRequest request) => Permitted(user.Has, request.Type) && level switch
    {
        ApprovalLevels.Executive => user.Roles.Contains(Roles.FinanceManager) || user.Roles.Contains(Roles.GeneralManager),
        ApprovalLevels.SalesManager => user.Roles.Contains(Roles.SalesManager) && user.BranchId == request.BranchId,
        _ => user.Roles.Contains(Roles.FieldSupervisor) && user.BranchId == request.BranchId && (request.TeamId is null || user.TeamId == request.TeamId),
    };
}

/// <summary>
/// محرك الاعتماد والتصعيد (UC-21): تنفيذ <see cref="IApprovalService"/>.
/// الأثر يُنفَّذ في الوحدة صاحبة المستند قبل حفظ القرار، فإن فشل (نقص مخزون مثلاً) بقي الطلب مفتوحاً كما هو.
/// </summary>
public sealed class ApprovalService(
    IGovernanceDbContext db,
    ICurrentUser user,
    IUserDirectory users,
    INotifier notifier,
    IPolicyProvider policies,
    IEnumerable<IApprovalEffect> effects,
    TimeProvider time) : IApprovalService
{
    public async Task<Guid> SubmitAsync(ApprovalSubmission submission, CancellationToken cancellationToken)
    {
        var s = submission;
        var now = time.GetUtcNow().UtcDateTime;

        // إعادة تقديم المستند نفسه تُلغي الطلب المفتوح السابق
        var previous = await db.ApprovalRequests.Where(r => r.Type == s.Type && r.SourceId == s.SourceId && r.Status == ApprovalStatus.Pending).ToListAsync(cancellationToken);
        foreach (var p in previous)
        {
            p.Cancel(s.RequestedById, s.RequestedByName, now);
        }

        var level1 = await policies.GetDecimalAsync(PolicyKeys.ApprovalLevel1MaxAmount, 500_000, cancellationToken);
        var level2 = await policies.GetDecimalAsync(PolicyKeys.ApprovalLevel2MaxAmount, 2_000_000, cancellationToken);
        var requester = (await users.GetUsersAsync([s.RequestedById], cancellationToken)) is [var found] ? found : null;
        var requesterLevel = requester is null ? 0 : ApprovalAuthority.LevelOf(requester.Roles);

        var request = ApprovalRequest.Submit(
            s.Type, s.SourceId, s.Title, s.Reference, s.Reason, s.Amount, s.DocumentValue, s.CompanyId, s.BranchId, s.TeamId,
            s.RequestedById, s.RequestedByName, ApprovalLevels.ForAmount(s.Amount, level1, level2), requesterLevel + 1, now,
            await WindowAsync(cancellationToken));
        db.ApprovalRequests.Add(request);
        await db.SaveChangesAsync(cancellationToken);

        await NotifyLevelAsync(request, "طلب اعتماد جديد", NotificationLevel.Warning, cancellationToken);
        return request.Id;
    }

    public async Task<Result<DecisionResult>> DecideAsync(Guid requestId, ApprovalDecision decision, string? note, CancellationToken cancellationToken)
    {
        var request = await db.ApprovalRequests.Include(r => r.Steps).FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken);
        return request is null ? GovernanceErrors.ApprovalNotFound : await DecideAsync(request, decision, note, cancellationToken);
    }

    public async Task<Result<DecisionResult>> DecideBySourceAsync(string type, Guid sourceId, ApprovalDecision decision, string? note, CancellationToken cancellationToken)
    {
        var request = await db.ApprovalRequests.Include(r => r.Steps)
            .Where(r => r.Type == type && r.SourceId == sourceId && r.Status == ApprovalStatus.Pending)
            .FirstOrDefaultAsync(cancellationToken);
        return request is null ? GovernanceErrors.ApprovalNotFound : await DecideAsync(request, decision, note, cancellationToken);
    }

    public async Task CancelAsync(string type, Guid sourceId, CancellationToken cancellationToken)
    {
        var pending = await db.ApprovalRequests.Where(r => r.Type == type && r.SourceId == sourceId && r.Status == ApprovalStatus.Pending).ToListAsync(cancellationToken);
        foreach (var r in pending)
        {
            r.Cancel(user.UserId, user.FullName ?? "—", time.GetUtcNow().UtcDateTime);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// التصعيد الآلي (يشغّله Hangfire دورياً): كل طلب تجاوز مهلته يُرفع للمستوى الأعلى ويُشعَر معتمِدوه ومنشئه.
    /// </summary>
    public async Task<int> EscalateOverdueAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var window = await WindowAsync(cancellationToken);
        var overdue = await db.ApprovalRequests.Include(r => r.Steps)
            .Where(r => r.Status == ApprovalStatus.Pending && r.DueAtUtc <= now)
            .Take(200)
            .ToListAsync(cancellationToken);
        var escalated = overdue.Where(r => r.EscalateIfOverdue(now, window)).ToList();
        if (escalated.Count == 0)
        {
            return 0;
        }

        await db.SaveChangesAsync(cancellationToken);
        foreach (var r in escalated)
        {
            await NotifyLevelAsync(r, "طلب اعتماد مُصعَّد (تجاوز المهلة)", NotificationLevel.Critical, cancellationToken);
            await notifier.NotifyAsync(
                [r.RequestedById],
                new NotificationMessage("approval.escalated", $"صُعِّد طلبك: {r.Title}", $"لم يُتخذ قرار في المهلة، فأُحيل إلى {ApprovalLevels.Name(r.CurrentLevel)}.",
                    NotificationLevel.Info, "gov.approvals"),
                cancellationToken);
        }

        return escalated.Count;
    }

    private async Task<Result<DecisionResult>> DecideAsync(ApprovalRequest request, ApprovalDecision decision, string? note, CancellationToken cancellationToken)
    {
        // دفاع في العمق: نقاط القرار كلها محمية بالصلاحية، والمحرك يتحقق بنفسه أيضاً (ومنها صلاحية النوع)
        if (!ApprovalAuthority.Permitted(user.HasPermission, request.Type))
        {
            return GovernanceErrors.ApprovalNotPermitted(request.Type);
        }

        var authority = ApprovalAuthority.For(user.Roles, user.Scope.CompanyId, user.Scope.BranchId, user.Scope.TeamId, request);
        if (authority == 0)
        {
            return ApprovalAuthority.LevelOf(user.Roles) == 0 ? GovernanceErrors.ApprovalNotAnApprover : GovernanceErrors.ApprovalOutOfScope;
        }

        var approver = new Approver(user.UserId, user.FullName ?? user.UserName ?? "—", authority);
        var now = time.GetUtcNow().UtcDateTime;
        var decided = request.Decide(approver, (Decision)decision, note, now, await WindowAsync(cancellationToken));
        if (decided.IsFailure)
        {
            return decided.Error;
        }

        if (decided.Value)
        {
            // القرار نهائي: الأثر أولاً في الوحدة صاحبة المستند؛ إن فشل لا يُحفظ القرار
            var effect = effects.FirstOrDefault(e => e.Type == request.Type);
            if (effect is not null)
            {
                var applied = await effect.ApplyAsync(
                    new ApprovalOutcome(request.Id, request.Type, request.SourceId, decision, approver.Id, approver.Name, request.DecisionNote), cancellationToken);
                if (applied.IsFailure)
                {
                    return applied.Error;
                }
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        if (decided.Value)
        {
            var (verb, level) = decision switch
            {
                ApprovalDecision.Approve => ("اعتُمد", NotificationLevel.Success),
                ApprovalDecision.Reject => ("رُفض", NotificationLevel.Critical),
                _ => ("أُعيد للتعديل", NotificationLevel.Warning),
            };
            await notifier.NotifyAsync(
                [request.RequestedById],
                new NotificationMessage($"approval.{decision.ToString().ToLowerInvariant()}", $"{verb}: {request.Title}",
                    $"قرار {approver.Name}{(request.DecisionNote is null ? string.Empty : $" — «{request.DecisionNote}»")}", level, "gov.approvals"),
                cancellationToken);
        }
        else
        {
            await NotifyLevelAsync(request, "طلب اعتماد أُحيل إليك", NotificationLevel.Warning, cancellationToken);
        }

        return new DecisionResult(request.Id, request.Status.ToString(), request.CurrentLevel, request.RequiredLevel, decided.Value);
    }

    private async Task NotifyLevelAsync(ApprovalRequest request, string title, NotificationLevel level, CancellationToken cancellationToken)
    {
        var company = await users.GetCompanyUsersAsync(request.CompanyId, cancellationToken);
        var targets = company.Where(u => u.IsActive && u.Id != request.RequestedById && ApprovalAuthority.Covers(u, request.CurrentLevel, request)).Select(u => u.Id).ToList();
        await notifier.NotifyAsync(
            targets,
            new NotificationMessage("approval.pending", $"{title}: {request.Title}",
                $"{request.RequestedByName} · {request.Reason} · {request.Amount:N0} ر.ي", level, "gov.approvals"),
            cancellationToken);
    }

    private async Task<TimeSpan> WindowAsync(CancellationToken cancellationToken) =>
        TimeSpan.FromHours(await policies.GetIntAsync(PolicyKeys.ApprovalEscalationHours, 24, cancellationToken));
}
