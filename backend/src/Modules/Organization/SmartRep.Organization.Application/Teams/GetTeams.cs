using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Application.Teams;

public sealed record GetTeamsQuery(PageRequest Page, Guid? BranchId) : IQuery<PagedResult<TeamResponse>>;

internal sealed class GetTeamsHandler(IOrganizationDbContext db, IUserDirectory users)
    : IQueryHandler<GetTeamsQuery, PagedResult<TeamResponse>>
{
    public async Task<Result<PagedResult<TeamResponse>>> Handle(GetTeamsQuery query, CancellationToken cancellationToken)
    {
        var rows = from t in db.Teams.AsNoTracking()
                   join b in db.Branches.AsNoTracking() on t.BranchId equals b.Id
                   join te in db.Territories.AsNoTracking() on t.TerritoryId equals te.Id into territory
                   from te in territory.DefaultIfEmpty()
                   select new { t, BranchName = b.Name, TerritoryName = te == null ? null : te.Name };

        if (query.BranchId is { } branchId)
        {
            rows = rows.Where(r => r.t.BranchId == branchId);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            rows = rows.Where(r => r.t.Name.Contains(term) || r.t.Code.Contains(term));
        }

        var total = await rows.CountAsync(cancellationToken);
        var page = await rows
            .OrderBy(r => r.t.Code)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .ToListAsync(cancellationToken);

        // المشرف وعدد المناديب من دليل المستخدمين (مصدر العضوية)، لا من نسخة محلية قد تتأخر: أعضاء فرق الصفحة وحدها
        var people = await users.GetTeamMembersAsync([.. page.Select(r => r.t.Id)], cancellationToken);
        var items = page.Select(r =>
        {
            var lead = people.FirstOrDefault(p => p.TeamId == r.t.Id && p.Roles.Contains(Roles.FieldSupervisor));
            return new TeamResponse(
                r.t.Id, r.t.BranchId, r.BranchName, r.t.TerritoryId, r.TerritoryName, r.t.Code, r.t.Name,
                lead?.Id, lead?.FullName, people.Count(p => p.TeamId == r.t.Id && p.Roles.Contains(Roles.SalesRep)), r.t.IsActive);
        }).ToList();

        return new PagedResult<TeamResponse>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}
