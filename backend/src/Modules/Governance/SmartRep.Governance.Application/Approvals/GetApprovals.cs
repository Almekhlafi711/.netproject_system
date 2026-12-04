using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Application.Approvals;

// مركز الاعتمادات: صندوق القرار بحسب منظور المستخدم.

public sealed record ApprovalStepView(string Action, int Level, string LevelName, string ActorName, string? Note, DateTime AtUtc);

public sealed record ApprovalCard(
    Guid Id, string Type, Guid SourceId, string Title, string? Reference, string Reason, decimal Amount, decimal DocumentValue,
    string RequestedByName, DateTime RequestedAtUtc, int RequiredLevel, int CurrentLevel, string CurrentLevelName, string Status,
    DateTime DueAtUtc, bool Overdue, int EscalationCount, DateTime? DecidedAtUtc, string? DecidedByName, string? DecisionNote,
    string Execution, string? ExecutionError, DateTime? ExecutedAtUtc, bool CanDecide, bool IsMine, IReadOnlyList<ApprovalStepView> Steps);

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
                r.Execution.ToString(), r.ExecutionError, r.ExecutedAtUtc, canDecide, r.RequestedById == me,
                r.Steps.OrderBy(s => s.AtUtc).Select(s => new ApprovalStepView(s.Action.ToString(), s.Level, ApprovalLevels.Name(s.Level), s.ActorName, s.Note, s.AtUtc)).ToList());
        });

        return (query.Box == ApprovalBox.Mine ? cards.Where(c => c.CanDecide) : cards).ToList();
    }
}
