using SmartRep.Application.Abstractions.Messaging;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Application.Approvals;

public sealed record ApprovalTypeCount(string Type, int Pending);

public sealed record ApprovalStats(int AwaitingMe, int PendingInScope, int Overdue, int EscalatedOpen, int DecidedToday, double AverageDecisionHours, IReadOnlyList<ApprovalTypeCount> ByType);

public sealed record GetApprovalStatsQuery : IQuery<ApprovalStats>;

internal sealed class GetApprovalStatsHandler(IQueryHandler<GetApprovalsQuery, IReadOnlyList<ApprovalCard>> inbox, TimeProvider time)
    : IQueryHandler<GetApprovalStatsQuery, ApprovalStats>
{
    public async Task<Result<ApprovalStats>> Handle(GetApprovalStatsQuery query, CancellationToken cancellationToken)
    {
        var pending = (await inbox.Handle(new GetApprovalsQuery(ApprovalBox.Pending, null), cancellationToken)).Value;
        var history = (await inbox.Handle(new GetApprovalsQuery(ApprovalBox.History, null), cancellationToken)).Value;
        var todayStart = time.GetUtcNow().UtcDateTime.AddHours(3).Date.AddHours(-3);
        var decided = history.Where(h => h.DecidedAtUtc is not null && h.Status != "Cancelled").ToList();
        return new ApprovalStats(
            pending.Count(p => p.CanDecide),
            pending.Count,
            pending.Count(p => p.Overdue),
            pending.Count(p => p.EscalationCount > 0),
            decided.Count(h => h.DecidedAtUtc >= todayStart),
            decided.Count == 0 ? 0 : Math.Round(decided.Average(h => (h.DecidedAtUtc!.Value - h.RequestedAtUtc).TotalHours), 1),
            pending.GroupBy(p => p.Type).Select(g => new ApprovalTypeCount(g.Key, g.Count())).ToList());
    }
}
