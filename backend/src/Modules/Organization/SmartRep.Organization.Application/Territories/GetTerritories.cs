using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Application.Territories;

public sealed record GetTerritoriesQuery(PageRequest Page, Guid? BranchId) : IQuery<PagedResult<TerritoryResponse>>;

internal sealed class GetTerritoriesHandler(IOrganizationDbContext db)
    : IQueryHandler<GetTerritoriesQuery, PagedResult<TerritoryResponse>>
{
    public async Task<Result<PagedResult<TerritoryResponse>>> Handle(GetTerritoriesQuery query, CancellationToken cancellationToken)
    {
        // ربط (Join) داخل نفس الوحدة لجلب اسم الفرع مع المنطقة في استعلام واحد
        var rows = from t in db.Territories.AsNoTracking()
                   join b in db.Branches.AsNoTracking() on t.BranchId equals b.Id
                   select new { t, b.Name };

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
        var items = await rows
            .OrderBy(r => r.t.Code)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .Select(r => new TerritoryResponse(r.t.Id, r.t.BranchId, r.Name, r.t.Code, r.t.Name, r.t.Description, r.t.IsActive))
            .ToListAsync(cancellationToken);

        return new PagedResult<TerritoryResponse>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}
