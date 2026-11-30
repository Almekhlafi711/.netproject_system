using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Salespersons;

/// <summary>مندوب الـ ERP كما يُعرض لاختياره عند إنشاء حساب مندوب (D1).</summary>
public sealed record SalespersonItem(
    Guid Id, string Code, string Name, string? Phone, Guid BranchId, string? BranchName, bool IsActive,
    Guid? UserId, string? UserName, DateTime? SyncedAtUtc);

/// <summary>مندوبو الـ ERP في الشركة: <paramref name="Linked"/> false = المتاحون لربط حساب جديد.</summary>
public sealed record GetSalespersonsQuery(PageRequest Page, bool? Linked, bool? IsActive) : IQuery<PagedResult<SalespersonItem>>;

internal sealed class GetSalespersonsHandler(IIdentityDbContext db, IOrganizationDirectory organization, ICurrentUser currentUser)
    : IQueryHandler<GetSalespersonsQuery, PagedResult<SalespersonItem>>
{
    public async Task<Result<PagedResult<SalespersonItem>>> Handle(GetSalespersonsQuery query, CancellationToken cancellationToken)
    {
        var companyId = currentUser.Scope.CompanyId;
        var rows = db.Salespersons.AsNoTracking().Where(s => s.CompanyId == companyId && companyId != null);

        if (query.Linked is { } linked)
        {
            rows = linked ? rows.Where(s => s.UserId != null) : rows.Where(s => s.UserId == null);
        }

        if (query.IsActive is { } active)
        {
            rows = rows.Where(s => s.IsActive == active);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            rows = rows.Where(s => s.Code.Contains(term) || s.Name.Contains(term));
        }

        var total = await rows.CountAsync(cancellationToken);
        var page = await rows
            .OrderBy(s => s.Code)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .GroupJoin(db.Users, s => s.UserId, u => u.Id, (s, users) => new { s, users })
            .SelectMany(x => x.users.DefaultIfEmpty(), (x, u) => new
            {
                x.s.Id, x.s.Code, x.s.Name, x.s.Phone, x.s.BranchId, x.s.IsActive, x.s.UserId, UserName = u == null ? null : u.UserName, x.s.SyncedAtUtc,
            })
            .ToListAsync(cancellationToken);

        var names = page.Count == 0
            ? new Dictionary<Guid, string>()
            : await organization.GetNamesAsync([.. page.Select(p => p.BranchId).Distinct()], cancellationToken);

        var items = page
            .Select(p => new SalespersonItem(
                p.Id, p.Code, p.Name, p.Phone, p.BranchId, names.GetValueOrDefault(p.BranchId), p.IsActive, p.UserId, p.UserName, p.SyncedAtUtc))
            .ToList();
        return new PagedResult<SalespersonItem>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}
