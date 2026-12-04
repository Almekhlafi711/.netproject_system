using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Application.Approvals;

public sealed record ApprovalStats(int AwaitingMe, int PendingInScope, int Overdue, int EscalatedOpen, int DecidedToday, double AverageDecisionHours, IReadOnlyList<ApprovalTypeCount> ByType);

public sealed record GetApprovalStatsQuery : IQuery<ApprovalStats>;

/// <summary>
/// إحصاءات مركز الاعتمادات، **تُعدّ في القاعدة** على كل ما في نطاق المستخدم (كانت من أول 150 طلباً فتخطئ بعدها).
/// ومتوسط زمن القرار على قرارات آخر 30 يوماً.
/// </summary>
internal sealed class GetApprovalStatsHandler(IGovernanceDbContext db, ICurrentUser user, TimeProvider time)
    : IQueryHandler<GetApprovalStatsQuery, ApprovalStats>
{
    public const int AverageWindowDays = 30;

    public async Task<Result<ApprovalStats>> Handle(GetApprovalStatsQuery query, CancellationToken cancellationToken)
    {
        var viewer = ApprovalViewer.Of(user);
        var now = time.GetUtcNow().UtcDateTime;
        var todayStart = now.AddHours(3).Date.AddHours(-3); // يوم الشركة (اليمن، UTC+3)
        var visible = db.ApprovalRequests.AsNoTracking().Where(ApprovalVisibility.Visible(viewer));

        var awaitingMe = await db.ApprovalRequests.AsNoTracking().CountAsync(ApprovalVisibility.Decidable(viewer), cancellationToken);

        var pending = await visible.Where(r => r.Status == ApprovalStatus.Pending)
            .GroupBy(r => r.Type)
            .Select(g => new { Type = g.Key, Count = g.Count(), Overdue = g.Count(r => r.DueAtUtc < now), Escalated = g.Count(r => r.EscalationCount > 0) })
            .ToListAsync(cancellationToken);

        // القرار لا الإلغاء: الملغى سحبه صاحبه ولم يقرر فيه أحد
        var decided = visible.Where(r => r.Status != ApprovalStatus.Pending && r.Status != ApprovalStatus.Cancelled && r.DecidedAtUtc != null);
        var decidedToday = await decided.CountAsync(r => r.DecidedAtUtc >= todayStart, cancellationToken);
        var since = now.AddDays(-AverageWindowDays);
        var recent = await decided.Where(r => r.DecidedAtUtc >= since)
            .Select(r => new { r.RequestedAtUtc, DecidedAtUtc = r.DecidedAtUtc!.Value })
            .ToListAsync(cancellationToken);

        return new ApprovalStats(
            awaitingMe,
            pending.Sum(p => p.Count),
            pending.Sum(p => p.Overdue),
            pending.Sum(p => p.Escalated),
            decidedToday,
            recent.Count == 0 ? 0 : Math.Round(recent.Average(d => (d.DecidedAtUtc - d.RequestedAtUtc).TotalHours), 1),
            pending.OrderByDescending(p => p.Count).ThenBy(p => p.Type, StringComparer.Ordinal).Select(p => new ApprovalTypeCount(p.Type, p.Count)).ToList());
    }
}
