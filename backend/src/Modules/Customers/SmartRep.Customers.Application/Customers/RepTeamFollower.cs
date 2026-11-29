using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Events;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Customers.Application.Customers;

/// <summary>نقل مندوب بين الفرق: عملاؤه الحاليون ينتقلون لنطاق فريقه الجديد (يراهم مشرفه الجديد فوراً).</summary>
internal sealed class RepTeamFollower(ICustomersDbContext db) : IDomainEventHandler<TeamMembershipChangedEvent>
{
    public async Task Handle(TeamMembershipChangedEvent e, CancellationToken cancellationToken)
    {
        if (e.Kind != StaffingKinds.Rep)
        {
            return;
        }

        var customers = await db.Customers.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(c => c.CompanyId == e.CompanyId && c.CurrentRepId == e.UserId)
            .ToListAsync(cancellationToken);
        // كل عميل يُحدَّث (لا Any التي تتوقف عند أول تغيير)
        var moved = customers.Where(c => c.FollowRepTeam(e.UserId, e.ToTeamId)).ToList();
        if (moved.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
