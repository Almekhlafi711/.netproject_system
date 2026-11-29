using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Domain;
using SmartRep.Customers.Domain.Customers;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Customers;

// ============================================================================
// استعلامات العملاء (FR-02، FR-07). كل استعلام يمر بمرشح النطاق في القاعدة:
// المندوب يرى عملاءه فقط، والمشرف عملاء فريقه، ومدير المبيعات فرعه، والإدارة الشركة كلها.
// الأسماء من الوحدات الأخرى (الفرع، المنطقة، قائمة الأسعار) تُجلب دفعة واحدة عبر العقود.
// ============================================================================

public sealed record CustomerListItem(
    Guid Id, string Code, string Name, CustomerSegment Segment, CustomerStatus Status,
    Guid BranchId, string? BranchName, Guid? TerritoryId, string? TerritoryName,
    Guid? CurrentRepId, string? CurrentRepName, string? Phone, string? City,
    decimal CreditLimit, int PaymentTermDays, string? PriceListName, bool HasLocation,
    decimal? Latitude, decimal? Longitude, DateTime CreatedAtUtc,
    decimal Balance = 0, decimal Overdue = 0, DateOnly? LastSale = null, string? ContactPerson = null);

public sealed record SegmentCount(CustomerSegment Segment, int Count);

public sealed record CustomerStats(
    int Total, int Active, int Suspended, int Unassigned, int WithoutLocation, int NewThisMonth,
    decimal TotalCreditLimit, IReadOnlyList<SegmentCount> BySegment);

public sealed record AssignmentResponse(
    Guid Id, Guid RepId, string RepName, DateOnly ValidFrom, DateOnly? ValidTo, bool IsCurrent,
    DebtResponsibility? DebtResponsibility, string? Reason, string? PreviousRepName, string AssignedByName, DateTime AssignedAtUtc);

public sealed record CustomerDetail(
    Guid Id, string Code, string Name, string? LegalName, CustomerSegment Segment, CustomerStatus Status, string? StatusReason,
    Guid BranchId, string? BranchName, Guid? TerritoryId, string? TerritoryName,
    string? ContactPerson, string? Phone, string? City, string? Address,
    decimal? Latitude, decimal? Longitude, int? GeofenceMeters, string? TaxNumber, string? CommercialRegister, string? Notes,
    decimal CreditLimit, int PaymentTermDays, Guid? PriceListId, string? PriceListName,
    Guid? CurrentRepId, string? CurrentRepName, Guid? SourceProspectId,
    DateTime CreatedAtUtc, DateTime? ModifiedAtUtc, IReadOnlyList<AssignmentResponse> Assignments);

public sealed record AssignmentLogItem(
    Guid CustomerId, string CustomerCode, string CustomerName, string RepName, string? PreviousRepName,
    DateOnly ValidFrom, DebtResponsibility? DebtResponsibility, string? Reason, string AssignedByName, DateTime AssignedAtUtc);

public sealed record RepPortfolio(Guid RepId, string Name, Guid? TeamId, int Customers, int Active, decimal TotalCreditLimit);

// ---------------------------------------------------------------------------

public sealed record GetCustomersQuery(
    PageRequest Page, CustomerStatus? Status, CustomerSegment? Segment, Guid? TerritoryId, Guid? RepId, bool? Unassigned)
    : IQuery<PagedResult<CustomerListItem>>;

internal sealed class GetCustomersHandler(ICustomersDbContext db, IOrganizationDirectory organization, ICatalogDirectory catalog, ISalesDirectory sales, TimeProvider time)
    : IQueryHandler<GetCustomersQuery, PagedResult<CustomerListItem>>
{
    public async Task<Result<PagedResult<CustomerListItem>>> Handle(GetCustomersQuery query, CancellationToken cancellationToken)
    {
        var customers = db.Customers.AsNoTracking();
        if (query.Status is { } status)
        {
            customers = customers.Where(c => c.Status == status);
        }

        if (query.Segment is { } segment)
        {
            customers = customers.Where(c => c.Segment == segment);
        }

        if (query.TerritoryId is { } territoryId)
        {
            customers = customers.Where(c => c.TerritoryId == territoryId);
        }

        if (query.RepId is { } repId)
        {
            customers = customers.Where(c => c.CurrentRepId == repId);
        }

        if (query.Unassigned == true)
        {
            customers = customers.Where(c => c.CurrentRepId == null);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            customers = customers.Where(c => c.Name.Contains(term) || c.Code.Contains(term) || (c.Phone != null && c.Phone.Contains(term)));
        }

        var total = await customers.CountAsync(cancellationToken);
        var rows = await customers
            .OrderBy(c => c.Code)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .ToListAsync(cancellationToken);

        var names = await organization.GetNamesAsync(
            rows.Select(r => r.BranchId).Concat(rows.Where(r => r.TerritoryId.HasValue).Select(r => r.TerritoryId!.Value)).Distinct().ToList(),
            cancellationToken);
        var priceLists = await catalog.GetPriceListNamesAsync(
            rows.Where(r => r.PriceListId.HasValue).Select(r => r.PriceListId!.Value).Distinct().ToList(), cancellationToken);

        // الرصيد والمتأخر من وحدة المبيعات بتجميع واحد لصفحة القائمة فقط
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime.AddHours(3));
        var balances = await sales.GetBalancesAsync(rows.Select(r => r.Id).ToList(), today, cancellationToken);

        var items = rows.Select(c =>
        {
            var b = balances.GetValueOrDefault(c.Id);
            return new CustomerListItem(
                c.Id, c.Code, c.Name, c.Segment, c.Status,
                c.BranchId, names.GetValueOrDefault(c.BranchId), c.TerritoryId, c.TerritoryId is { } t ? names.GetValueOrDefault(t) : null,
                c.CurrentRepId, c.CurrentRepName, c.Phone, c.City, c.CreditLimit, c.PaymentTermDays,
                c.PriceListId is { } p ? priceLists.GetValueOrDefault(p) : null,
                c.Latitude.HasValue && c.Longitude.HasValue, c.Latitude, c.Longitude, c.CreatedAtUtc,
                b?.Balance ?? 0, b?.Overdue ?? 0, b?.LastSale, c.ContactPerson);
        }).ToList();

        return new PagedResult<CustomerListItem>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}

public sealed record GetCustomerStatsQuery : IQuery<CustomerStats>;

internal sealed class GetCustomerStatsHandler(ICustomersDbContext db, TimeProvider time) : IQueryHandler<GetCustomerStatsQuery, CustomerStats>
{
    public async Task<Result<CustomerStats>> Handle(GetCustomerStatsQuery query, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        var rows = await db.Customers.AsNoTracking()
            .Select(c => new { c.Status, c.Segment, c.CurrentRepId, c.Latitude, c.CreditLimit, c.CreatedAtUtc })
            .ToListAsync(cancellationToken);

        return new CustomerStats(
            rows.Count,
            rows.Count(r => r.Status == CustomerStatus.Active),
            rows.Count(r => r.Status == CustomerStatus.Suspended),
            rows.Count(r => r.CurrentRepId == null),
            rows.Count(r => r.Latitude == null),
            rows.Count(r => r.CreatedAtUtc >= monthStart),
            rows.Sum(r => r.CreditLimit),
            rows.GroupBy(r => r.Segment).Select(g => new SegmentCount(g.Key, g.Count())).OrderByDescending(s => s.Count).ToList());
    }
}

public sealed record GetCustomerQuery(Guid Id) : IQuery<CustomerDetail>;

internal sealed class GetCustomerHandler(ICustomersDbContext db, IOrganizationDirectory organization, ICatalogDirectory catalog)
    : IQueryHandler<GetCustomerQuery, CustomerDetail>
{
    public async Task<Result<CustomerDetail>> Handle(GetCustomerQuery query, CancellationToken cancellationToken)
    {
        var c = await db.Customers.AsNoTracking().Include(x => x.Assignments).FirstOrDefaultAsync(x => x.Id == query.Id, cancellationToken);
        if (c is null)
        {
            return CustomersErrors.CustomerNotFound;
        }

        var names = await organization.GetNamesAsync(
            c.TerritoryId is { } t ? [c.BranchId, t] : [c.BranchId], cancellationToken);
        var priceList = c.PriceListId is { } pid ? await catalog.GetPriceListAsync(pid, cancellationToken) : null;

        var assignments = c.Assignments
            .OrderByDescending(a => a.ValidFrom)
            .Select(a => new AssignmentResponse(
                a.Id, a.RepId, a.RepName, a.ValidFrom, a.ValidTo, a.ValidTo is null, a.DebtResponsibility, a.Reason,
                a.PreviousRepName, a.AssignedByName, a.AssignedAtUtc))
            .ToList();

        return new CustomerDetail(
            c.Id, c.Code, c.Name, c.LegalName, c.Segment, c.Status, c.StatusReason,
            c.BranchId, names.GetValueOrDefault(c.BranchId), c.TerritoryId, c.TerritoryId is { } tid ? names.GetValueOrDefault(tid) : null,
            c.ContactPerson, c.Phone, c.City, c.Address, c.Latitude, c.Longitude, c.GeofenceMeters, c.TaxNumber, c.CommercialRegister, c.Notes,
            c.CreditLimit, c.PaymentTermDays, c.PriceListId, priceList?.Name,
            c.CurrentRepId, c.CurrentRepName, c.SourceProspectId, c.CreatedAtUtc, c.ModifiedAtUtc, assignments);
    }
}

/// <summary>سجل التحويلات والإسنادات الأخير عبر كل العملاء ضمن النطاق.</summary>
public sealed record GetAssignmentLogQuery(PageRequest Page, Guid? RepId) : IQuery<PagedResult<AssignmentLogItem>>;

internal sealed class GetAssignmentLogHandler(ICustomersDbContext db) : IQueryHandler<GetAssignmentLogQuery, PagedResult<AssignmentLogItem>>
{
    public async Task<Result<PagedResult<AssignmentLogItem>>> Handle(GetAssignmentLogQuery query, CancellationToken cancellationToken)
    {
        // الربط بجدول العملاء يطبّق مرشح النطاق على الإسنادات أيضاً
        var rows = from a in db.CustomerAssignments.AsNoTracking()
                   join c in db.Customers.AsNoTracking() on a.CustomerId equals c.Id
                   select new { a, c.Code, c.Name };

        if (query.RepId is { } repId)
        {
            rows = rows.Where(r => r.a.RepId == repId);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            rows = rows.Where(r => r.Name.Contains(term) || r.Code.Contains(term) || r.a.RepName.Contains(term));
        }

        var total = await rows.CountAsync(cancellationToken);
        var items = await rows
            .OrderByDescending(r => r.a.AssignedAtUtc)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .Select(r => new AssignmentLogItem(
                r.a.CustomerId, r.Code, r.Name, r.a.RepName, r.a.PreviousRepName, r.a.ValidFrom, r.a.DebtResponsibility,
                r.a.Reason, r.a.AssignedByName, r.a.AssignedAtUtc))
            .ToListAsync(cancellationToken);

        return new PagedResult<AssignmentLogItem>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}

/// <summary>مناديب الفرع ومحفظة كل منهم (عدد العملاء وإجمالي حدودهم الائتمانية)، لشاشة الإسناد والتحويل.</summary>
public sealed record GetRepPortfoliosQuery(Guid? BranchId) : IQuery<IReadOnlyList<RepPortfolio>>;

internal sealed class GetRepPortfoliosHandler(ICustomersDbContext db, IUserDirectory users, ICurrentUser currentUser)
    : IQueryHandler<GetRepPortfoliosQuery, IReadOnlyList<RepPortfolio>>
{
    public async Task<Result<IReadOnlyList<RepPortfolio>>> Handle(GetRepPortfoliosQuery query, CancellationToken cancellationToken)
    {
        if (currentUser.Scope.CompanyId is not { } companyId)
        {
            return CustomersErrors.NoCompany;
        }

        var scope = currentUser.Scope;
        var reps = (await users.GetCompanyUsersAsync(companyId, cancellationToken))
            .Where(u => u.IsActive && u.Roles.Contains(Roles.SalesRep))
            .Where(u => scope.Level == ScopeLevel.Company
                ? query.BranchId is null || u.BranchId == query.BranchId
                : u.BranchId == scope.BranchId)
            .Where(u => scope.Level != ScopeLevel.Team || u.TeamId == scope.TeamId)
            .Where(u => scope.Level != ScopeLevel.Own || u.Id == scope.UserId)
            .ToList();

        var stats = await db.Customers.AsNoTracking()
            .Where(c => c.CurrentRepId != null)
            .GroupBy(c => c.CurrentRepId!.Value)
            .Select(g => new
            {
                RepId = g.Key,
                Count = g.Count(),
                Active = g.Count(c => c.Status == CustomerStatus.Active),
                Credit = g.Sum(c => c.CreditLimit),
            })
            .ToDictionaryAsync(x => x.RepId, cancellationToken);

        return reps
            .Select(r => stats.TryGetValue(r.Id, out var s)
                ? new RepPortfolio(r.Id, r.FullName, r.TeamId, s.Count, s.Active, s.Credit)
                : new RepPortfolio(r.Id, r.FullName, r.TeamId, 0, 0, 0))
            .OrderByDescending(r => r.Customers)
            .ToList();
    }
}
