using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Events;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Inventory.Application;

/// <summary>نقل مندوب بين الفرق: سيارته (موقع مخزونه) تنتقل لنطاق فريقه الجديد.</summary>
internal sealed class RepTeamFollower(IInventoryDbContext db) : IDomainEventHandler<TeamMembershipChangedEvent>
{
    public async Task Handle(TeamMembershipChangedEvent e, CancellationToken cancellationToken)
    {
        if (e.Kind != StaffingKinds.Rep)
        {
            return;
        }

        var vans = await db.Locations.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(l => l.CompanyId == e.CompanyId && l.RepId == e.UserId && l.TeamId != e.ToTeamId)
            .ToListAsync(cancellationToken);
        if (vans.Count > 0)
        {
            vans.ForEach(v => v.FollowRepTeam(e.ToTeamId));
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
