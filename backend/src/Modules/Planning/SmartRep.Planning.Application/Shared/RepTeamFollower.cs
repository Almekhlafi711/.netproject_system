using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Events;
using SmartRep.Planning.Application.Abstractions;
using SmartRep.Planning.Domain.Targets;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Planning.Application.Shared;

/// <summary>
/// نقل مندوب بين الفرق: خطط سيره الجارية والقادمة وأهداف الشهر الجاري وما بعده تنتقل لفريقه الجديد،
/// أما المنتهية فتبقى لفريقها (أداء الماضي يُنسب لمن أشرف عليه حينها).
/// </summary>
internal sealed class RepTeamFollower(IPlanningDbContext db) : IDomainEventHandler<TeamMembershipChangedEvent>
{
    public async Task Handle(TeamMembershipChangedEvent e, CancellationToken cancellationToken)
    {
        if (e.Kind != StaffingKinds.Rep)
        {
            return;
        }

        var plans = await db.RoutePlans.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(p => p.CompanyId == e.CompanyId && p.RepId == e.UserId && p.EndDate >= e.EffectiveDate && p.TeamId != e.ToTeamId)
            .ToListAsync(cancellationToken);
        plans.ForEach(p => p.MoveToTeam(e.ToTeamId));

        var month = SalesTarget.MonthOf(e.EffectiveDate);
        var targets = await db.SalesTargets.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(t => t.CompanyId == e.CompanyId && t.RepId == e.UserId && t.Month >= month && t.TeamId != e.ToTeamId)
            .ToListAsync(cancellationToken);
        targets.ForEach(t => t.MoveToTeam(e.ToTeamId));

        if (plans.Count + targets.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
