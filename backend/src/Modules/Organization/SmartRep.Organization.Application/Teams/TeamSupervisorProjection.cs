using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Events;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Organization.Application.Teams;

/// <summary>
/// انعكاس تكليف المشرف (حدث من وحدة الهوية): يحدّث «مشرف الفريق» في الهيكل. متساوي الأثر:
/// الإعفاء لا يمسح إلا إن كان المُعفى هو المسجل، فلا يهم ترتيب وصول حدثي الإعفاء والتكليف.
/// </summary>
internal sealed class TeamSupervisorProjection(IOrganizationDbContext db) : IDomainEventHandler<TeamMembershipChangedEvent>
{
    public async Task Handle(TeamMembershipChangedEvent e, CancellationToken cancellationToken)
    {
        if (e.Kind != StaffingKinds.Supervisor)
        {
            return;
        }

        var ids = new[] { e.FromTeamId, e.ToTeamId }.Where(t => t is not null).Select(t => t!.Value).ToList();
        var teams = await db.Teams.IgnoreQueryFilters([QueryFilters.DataScope]).Where(t => ids.Contains(t.Id)).ToListAsync(cancellationToken);
        foreach (var team in teams)
        {
            if (team.Id == e.ToTeamId)
            {
                team.SyncSupervisor(e.UserId);
            }
            else if (team.SupervisorUserId == e.UserId)
            {
                team.SyncSupervisor(null);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
