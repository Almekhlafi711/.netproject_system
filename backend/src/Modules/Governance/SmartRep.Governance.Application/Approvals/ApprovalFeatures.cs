using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Application.Approvals;

// ============================================================================
// مركز الاعتمادات: صندوق القرار بحسب منظور المستخدم، والإحصاءات، والقرار نفسه.
// ============================================================================

public sealed record ApprovalStepView(string Action, int Level, string LevelName, string ActorName, string? Note, DateTime AtUtc);

public sealed record ApprovalCard(
    Guid Id, string Type, Guid SourceId, string Title, string? Reference, string Reason, decimal Amount, decimal DocumentValue,
    string RequestedByName, DateTime RequestedAtUtc, int RequiredLevel, int CurrentLevel, string CurrentLevelName, string Status,
    DateTime DueAtUtc, bool Overdue, int EscalationCount, DateTime? DecidedAtUtc, string? DecidedByName, string? DecisionNote,
    bool CanDecide, bool IsMine, IReadOnlyList<ApprovalStepView> Steps);

/// <summary>منظور الصندوق: بانتظار قراري، كل المعلّق في نطاقي، طلباتي، المحسوم.</summary>
public enum ApprovalBox
{
    Mine = 0,
    Pending = 1,
    Requested = 2,
    History = 3,
}

public sealed record GetApprovalsQuery(ApprovalBox Box, string? Type) : IQuery<IReadOnlyList<ApprovalCard>>;

internal sealed class GetApprovalsHandler(IGovernanceDbContext db, ICurrentUser user, TimeProvider time) : IQueryHandler<GetApprovalsQuery, IReadOnlyList<ApprovalCard>>
{
    public async Task<Result<IReadOnlyList<ApprovalCard>>> Handle(GetApprovalsQuery query, CancellationToken cancellationToken)
    {
        var scope = user.Scope;
        var me = user.UserId;
        var now = time.GetUtcNow().UtcDateTime;
        var level = ApprovalAuthority.LevelOf(user.Roles);

        // الطلبات المرئية: طلباتي دائماً، وطلبات نطاق اعتمادي (الفريق للمشرف، الفرع لمدير المبيعات، الشركة للإدارة)
        var visible = db.ApprovalRequests.AsNoTracking().Include(r => r.Steps)
            .Where(r => r.CompanyId == scope.CompanyId)
            .Where(r => r.RequestedById == me
                        || level == ApprovalLevels.Executive
                        || (level == ApprovalLevels.SalesManager && r.BranchId == scope.BranchId)
                        || (level == ApprovalLevels.Supervisor && r.BranchId == scope.BranchId && (r.TeamId == null || r.TeamId == scope.TeamId)));
        if (!string.IsNullOrWhiteSpace(query.Type))
        {
            visible = visible.Where(r => r.Type == query.Type);
        }

        visible = query.Box switch
        {
            ApprovalBox.Requested => visible.Where(r => r.RequestedById == me),
            ApprovalBox.History => visible.Where(r => r.Status != ApprovalStatus.Pending),
            _ => visible.Where(r => r.Status == ApprovalStatus.Pending),
        };

        var rows = await (query.Box == ApprovalBox.History
                ? visible.OrderByDescending(r => r.DecidedAtUtc)
                : visible.OrderBy(r => r.DueAtUtc))
            .Take(150)
            .ToListAsync(cancellationToken);

        var cards = rows.Select(r =>
        {
            var authority = ApprovalAuthority.For(user.Roles, scope.CompanyId, scope.BranchId, scope.TeamId, r);
            var canDecide = r.Status == ApprovalStatus.Pending && r.RequestedById != me && authority >= r.CurrentLevel
                            && ApprovalAuthority.Permitted(user.HasPermission, r.Type);
            return new ApprovalCard(
                r.Id, r.Type, r.SourceId, r.Title, r.Reference, r.Reason, r.Amount, r.DocumentValue, r.RequestedByName, r.RequestedAtUtc,
                r.RequiredLevel, r.CurrentLevel, ApprovalLevels.Name(r.CurrentLevel), r.Status.ToString(), r.DueAtUtc,
                r.Status == ApprovalStatus.Pending && r.DueAtUtc < now, r.EscalationCount, r.DecidedAtUtc, r.DecidedByName, r.DecisionNote,
                canDecide, r.RequestedById == me,
                r.Steps.OrderBy(s => s.AtUtc).Select(s => new ApprovalStepView(s.Action.ToString(), s.Level, ApprovalLevels.Name(s.Level), s.ActorName, s.Note, s.AtUtc)).ToList());
        });

        return (query.Box == ApprovalBox.Mine ? cards.Where(c => c.CanDecide) : cards).ToList();
    }
}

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

public sealed record DecideApprovalCommand(Guid Id, ApprovalDecision Decision, string? Note) : ICommand<DecisionResult>;

internal sealed class DecideApprovalValidator : AbstractValidator<DecideApprovalCommand>
{
    public DecideApprovalValidator()
    {
        RuleFor(c => c.Decision).IsInEnum();
        RuleFor(c => c.Note).MaximumLength(500);
    }
}

internal sealed class DecideApprovalHandler(ApprovalService approvals) : ICommandHandler<DecideApprovalCommand, DecisionResult>
{
    public Task<Result<DecisionResult>> Handle(DecideApprovalCommand command, CancellationToken cancellationToken) =>
        approvals.DecideAsync(command.Id, command.Decision, command.Note, cancellationToken);
}
