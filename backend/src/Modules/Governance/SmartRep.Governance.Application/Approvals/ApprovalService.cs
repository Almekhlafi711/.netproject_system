using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.Governance.Domain;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Application.Approvals;

/// <summary>
/// محرك الاعتماد والتصعيد (UC-21): تنفيذ <see cref="IApprovalService"/>. الطلب يُفتح ويُسحب من أحداث المستندات
/// (<see cref="ApprovalRequestFollower"/>)، والقرار النهائي يُحفظ مع حدثه في معاملة واحدة، وأثره يُنفَّذ بعده في الوحدة صاحبة
/// المستند (<see cref="ExecuteApprovalDecision"/>).
/// </summary>
public sealed class ApprovalService(
    IGovernanceDbContext db,
    ICurrentUser user,
    IUserDirectory users,
    INotifier notifier,
    IPolicyProvider policies,
    TimeProvider time) : IApprovalService
{
    /// <summary>
    /// يفتح طلب المستند من حدثه بعد حفظ المستند (F2.2b): يحدد المستوى بحسب السياسة ويبدأ فوق مستوى المنشئ، ويُشعر المعتمِدين.
    /// آمن للتكرار: الطلب يحمل معرّف الحدث، فالحدث المُعاد لا يفتح طلباً ثانياً.
    /// </summary>
    internal async Task OpenAsync(ApprovalRequestedEvent s, CancellationToken cancellationToken)
    {
        if (await db.ApprovalRequests.AnyAsync(r => r.Id == s.EventId, cancellationToken))
        {
            return;
        }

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
            s.EventId, s.Type, s.SourceId, s.Title, s.Reference, s.Reason, s.Amount, s.DocumentValue, s.CompanyId, s.BranchId, s.TeamId,
            s.RequestedById, s.RequestedByName, ApprovalLevels.ForAmount(s.Amount, level1, level2), requesterLevel + 1, now,
            await WindowAsync(cancellationToken));
        db.ApprovalRequests.Add(request);
        await db.SaveChangesAsync(cancellationToken);

        await NotifyLevelAsync(request, "طلب اعتماد جديد", NotificationLevel.Warning, cancellationToken);
    }

    /// <summary>
    /// يلغي الطلب المفتوح لمستند ألغاه منشئه (F2.2b). إن لم يُفتح طلبه بعد (تعذّر فتحه ويُعاد) يُرمى استثناء فيُعاد السحب بعد
    /// فتحه، فلا يبقى طلب معلّق لمستند ملغى. وإن حُسم الطلب قبل السحب فلا شيء يُلغى.
    /// </summary>
    internal async Task WithdrawAsync(ApprovalWithdrawnEvent e, CancellationToken cancellationToken)
    {
        var requests = await db.ApprovalRequests.Where(r => r.Type == e.Type && r.SourceId == e.SourceId).ToListAsync(cancellationToken);
        if (requests.Count == 0)
        {
            throw new InvalidOperationException($"لم يُفتح بعد طلب اعتماد المستند {e.SourceId} ({e.Type})، فيُعاد سحبه بعد فتحه.");
        }

        var now = time.GetUtcNow().UtcDateTime;
        foreach (var r in requests.Where(r => r.Status == ApprovalStatus.Pending))
        {
            r.Cancel(e.WithdrawnById, e.WithdrawnByName, now);
        }

        await db.SaveChangesAsync(cancellationToken);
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
        return request is null ? GovernanceErrors.SourceApprovalNotOpen : await DecideAsync(request, decision, note, cancellationToken);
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

        // القرار النهائي وحدثه (في الـ Outbox) يُحفظان معاً، وسجل التدقيق معهما؛ والأثر يليه في الخلفية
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

        return new DecisionResult(request.Id, request.Status.ToString(), request.CurrentLevel, request.RequiredLevel, decided.Value, request.Execution.ToString());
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
