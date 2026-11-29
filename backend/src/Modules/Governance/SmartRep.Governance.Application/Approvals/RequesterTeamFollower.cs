using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Events;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Governance.Application.Approvals;

/// <summary>نقل مندوب بين الفرق: طلباته المعلّقة تُحال لمشرف فريقه الجديد بدل أن تبقى عند مشرف لم يعد مسؤولاً عنه.</summary>
internal sealed class RequesterTeamFollower(IGovernanceDbContext db) : IDomainEventHandler<TeamMembershipChangedEvent>
{
    public async Task Handle(TeamMembershipChangedEvent e, CancellationToken cancellationToken)
    {
        if (e.Kind != StaffingKinds.Rep)
        {
            return;
        }

        var pending = await db.ApprovalRequests
            .Where(r => r.CompanyId == e.CompanyId && r.RequestedById == e.UserId && r.Status == Domain.Approvals.ApprovalStatus.Pending)
            .ToListAsync(cancellationToken);
        var moved = pending.Where(r => r.FollowRequesterTeam(e.ToTeamId)).ToList();
        if (moved.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
