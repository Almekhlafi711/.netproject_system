using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Staffing;

public sealed record StaffMember(Guid Id, string Name, int Customers, DateTime? LastLoginAtUtc);

public sealed record StaffTeam(
    Guid Id, string Code, string Name, string? TerritoryName, StaffMember? Supervisor, IReadOnlyList<StaffMember> Reps, int Customers);

public sealed record StaffSupervisor(Guid Id, string Name, Guid? TeamId, string? TeamName);

public sealed record StaffingBoard(
    Guid BranchId, string BranchName, IReadOnlyList<StaffTeam> Teams, IReadOnlyList<StaffMember> UnassignedReps,
    IReadOnlyList<StaffSupervisor> Supervisors, IReadOnlyList<string> Warnings);

public sealed record GetStaffingBoardQuery(Guid? BranchId) : IQuery<StaffingBoard>;

internal sealed class GetStaffingBoardHandler(
    IIdentityDbContext db, ICurrentUser user, IOrganizationDirectory organization, ICustomerDirectory customers)
    : IQueryHandler<GetStaffingBoardQuery, StaffingBoard>
{
    public async Task<Result<StaffingBoard>> Handle(GetStaffingBoardQuery query, CancellationToken cancellationToken)
    {
        var branch = StaffingScope.Branch(user, query.BranchId);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        var branchId = branch.Value;
        var branchInfo = await organization.GetBranchAsync(branchId, cancellationToken);
        if (branchInfo is null || branchInfo.CompanyId != user.Scope.CompanyId)
        {
            return IdentityErrors.BranchOutOfScope;
        }

        var teams = (await organization.GetTeamsAsync(branchId, cancellationToken)).Where(t => t.IsActive).ToList();
        var people = await db.Users.AsNoTracking()
            .Where(u => u.CompanyId == user.Scope.CompanyId && u.BranchId == branchId && u.IsActive)
            .Where(u => u.UserRoles.Any(r => r.Role.Name == Roles.SalesRep || r.Role.Name == Roles.FieldSupervisor))
            .OrderBy(u => u.FullName)
            .Select(u => new { u.Id, u.FullName, u.TeamId, u.LastLoginAtUtc, IsSupervisor = u.UserRoles.Any(r => r.Role.Name == Roles.FieldSupervisor) })
            .ToListAsync(cancellationToken);

        var reps = people.Where(p => !p.IsSupervisor).ToList();
        var supervisors = people.Where(p => p.IsSupervisor).ToList();
        var counts = await customers.GetRepCustomerCountsAsync(reps.Select(r => r.Id).ToList(), cancellationToken);
        StaffMember Member(Guid id, string name, DateTime? login) => new(id, name, counts.GetValueOrDefault(id), login);

        var warnings = new List<string>();
        var staffTeams = teams.Select(t =>
        {
            var leads = supervisors.Where(s => s.TeamId == t.Id).ToList();
            if (leads.Count > 1)
            {
                warnings.Add($"للفريق «{t.Name}» أكثر من مشرف ({string.Join("، ", leads.Select(l => l.FullName))}); القرار يُحال لأولهم.");
            }

            var members = reps.Where(r => r.TeamId == t.Id).Select(r => Member(r.Id, r.FullName, r.LastLoginAtUtc)).ToList();
            var lead = leads.FirstOrDefault();
            if (lead is null && members.Count > 0)
            {
                warnings.Add($"الفريق «{t.Name}» بلا مشرف: لا أحد يعتمد طلبات مناديبه في المستوى الأول ولا يتابعهم على الخريطة.");
            }

            return new StaffTeam(
                t.Id, t.Code, t.Name, t.TerritoryName, lead is null ? null : new StaffMember(lead.Id, lead.FullName, 0, lead.LastLoginAtUtc),
                members, members.Sum(m => m.Customers));
        }).ToList();

        var teamIds = teams.Select(t => t.Id).ToHashSet();
        var unassigned = reps.Where(r => r.TeamId is null || !teamIds.Contains(r.TeamId.Value)).Select(r => Member(r.Id, r.FullName, r.LastLoginAtUtc)).ToList();
        if (unassigned.Count > 0)
        {
            warnings.Add($"{unassigned.Count} مندوب بلا فريق: لا يراهم أي مشرف، وتُحال طلباتهم مباشرة لمدير المبيعات.");
        }

        foreach (var idle in supervisors.Where(s => s.TeamId is null || !teamIds.Contains(s.TeamId.Value)))
        {
            warnings.Add($"المشرف «{idle.FullName}» لا يقود أي فريق، فلا يرى بيانات أحد.");
        }

        return new StaffingBoard(
            branchId, branchInfo.Name, staffTeams, unassigned,
            supervisors.Select(s => new StaffSupervisor(s.Id, s.FullName, s.TeamId, teams.FirstOrDefault(t => t.Id == s.TeamId)?.Name)).ToList(),
            warnings);
    }
}
