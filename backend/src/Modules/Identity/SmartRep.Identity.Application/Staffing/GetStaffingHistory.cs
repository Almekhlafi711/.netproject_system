using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Staffing;

public sealed record StaffingChangeView(
    Guid Id, string UserName, string Kind, string? FromTeam, string? ToTeam, string ChangedByName, string? Reason, DateTime AtUtc);

public sealed record GetStaffingHistoryQuery(Guid? BranchId) : IQuery<IReadOnlyList<StaffingChangeView>>;

internal sealed class GetStaffingHistoryHandler(IIdentityDbContext db, ICurrentUser user, IOrganizationDirectory organization)
    : IQueryHandler<GetStaffingHistoryQuery, IReadOnlyList<StaffingChangeView>>
{
    public async Task<Result<IReadOnlyList<StaffingChangeView>>> Handle(GetStaffingHistoryQuery query, CancellationToken cancellationToken)
    {
        var branch = StaffingScope.Branch(user, query.BranchId);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        var rows = await db.TeamChanges.AsNoTracking()
            .Where(c => c.CompanyId == user.Scope.CompanyId && c.BranchId == branch.Value)
            .OrderByDescending(c => c.AtUtc)
            .Take(100)
            .ToListAsync(cancellationToken);
        var ids = rows.SelectMany(r => new[] { r.FromTeamId, r.ToTeamId }).Where(t => t is not null).Select(t => t!.Value).Distinct().ToList();
        var names = await organization.GetNamesAsync(ids, cancellationToken);
        string? Name(Guid? id) => id is { } v ? names.GetValueOrDefault(v) : null;
        return rows.Select(r => new StaffingChangeView(r.Id, r.UserName, r.Kind, Name(r.FromTeamId), Name(r.ToTeamId), r.ChangedByName, r.Reason, r.AtUtc)).ToList();
    }
}
