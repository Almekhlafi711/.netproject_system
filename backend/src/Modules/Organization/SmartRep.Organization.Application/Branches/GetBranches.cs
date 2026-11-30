using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Application.Branches;

// استعلامات الفروع: قائمة مرقّمة مع بحث، وفرع واحد بالمعرّف.

public sealed record GetBranchesQuery(PageRequest Page, bool? IsActive) : IQuery<PagedResult<BranchResponse>>;

internal sealed class GetBranchesHandler(IOrganizationDbContext db)
    : IQueryHandler<GetBranchesQuery, PagedResult<BranchResponse>>
{
    public async Task<Result<PagedResult<BranchResponse>>> Handle(GetBranchesQuery query, CancellationToken cancellationToken)
    {
        // AsNoTracking: قراءة فقط، فلا داعي لتتبع التغييرات (أسرع وأقل استهلاكاً للذاكرة)
        var branches = db.Branches.AsNoTracking();

        if (query.IsActive is { } isActive)
        {
            branches = branches.Where(b => b.IsActive == isActive);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            branches = branches.Where(b => b.Name.Contains(term) || b.Code.Contains(term));
        }

        var total = await branches.CountAsync(cancellationToken);

        // الإسقاط (Select) إلى DTO داخل الاستعلام: SQL يجلب الأعمدة المطلوبة فقط
        var items = await branches
            .OrderBy(b => b.Code)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .Select(b => new BranchResponse(b.Id, b.Code, b.Name, b.City, b.Address, b.Phone, b.CostCenterCode, b.IsActive, b.SourceSystem, b.SyncedAtUtc, b.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return new PagedResult<BranchResponse>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}

public sealed record GetBranchByIdQuery(Guid Id) : IQuery<BranchResponse>;

internal sealed class GetBranchByIdHandler(IOrganizationDbContext db) : IQueryHandler<GetBranchByIdQuery, BranchResponse>
{
    public async Task<Result<BranchResponse>> Handle(GetBranchByIdQuery query, CancellationToken cancellationToken)
    {
        var branch = await db.Branches.AsNoTracking()
            .Where(b => b.Id == query.Id)
            .Select(b => new BranchResponse(b.Id, b.Code, b.Name, b.City, b.Address, b.Phone, b.CostCenterCode, b.IsActive, b.SourceSystem, b.SyncedAtUtc, b.CreatedAtUtc))
            .FirstOrDefaultAsync(cancellationToken);

        return branch is null ? Domain.OrganizationErrors.BranchNotFound : branch;
    }
}
