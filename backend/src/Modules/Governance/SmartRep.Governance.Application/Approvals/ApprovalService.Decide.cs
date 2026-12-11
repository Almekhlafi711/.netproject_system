using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Governance.Domain;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Application.Approvals;

public sealed partial class ApprovalService
{
    public async Task<Result<DecisionResult>> DecideAsync(Guid requestId, ApprovalDecision decision, string? note, CancellationToken cancellationToken)
    {
        var request = await db.ApprovalRequests.Include(r => r.Steps).Include(r => r.Parties).FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken);
        return request is null ? GovernanceErrors.ApprovalNotFound : await DecideAsync(request, decision, note, cancellationToken);
    }

    public async Task<Result<DecisionResult>> DecideBySourceAsync(string type, Guid sourceId, ApprovalDecision decision, string? note, CancellationToken cancellationToken)
    {
        var request = await db.ApprovalRequests.Include(r => r.Steps).Include(r => r.Parties)
            .Where(r => r.Type == type && r.SourceId == sourceId && r.Status == ApprovalStatus.Pending)
            .FirstOrDefaultAsync(cancellationToken);
        return request is null ? GovernanceErrors.SourceApprovalNotOpen : await DecideAsync(request, decision, note, cancellationToken);
    }

    private async Task<Result<DecisionResult>> DecideAsync(ApprovalRequest request, ApprovalDecision decision, string? note, CancellationToken cancellationToken)
    {
        // دفاع في العمق: نقاط القرار كلها محمية بالصلاحية، والمحرك يتحقق بنفسه أيضاً (ومنها صلاحية النوع)
        if (!ApprovalAuthority.Permitted(user.HasPermission, request.Type))
        {
            return GovernanceErrors.ApprovalNotPermitted(request.Type);
        }

        // خارج النطاق كأنه غير موجود (404): لا يعرف معتمِد فريقٍ أو فرعٍ آخر أن الطلب موجود
        var authority = ApprovalAuthority.For(user.Roles, user.Scope.CompanyId, user.Scope.BranchId, user.Scope.TeamId, request);
        if (authority == 0)
        {
            return ApprovalAuthority.LevelOf(user.Roles) == 0 ? GovernanceErrors.ApprovalNotAnApprover : GovernanceErrors.ApprovalNotFound;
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
}
