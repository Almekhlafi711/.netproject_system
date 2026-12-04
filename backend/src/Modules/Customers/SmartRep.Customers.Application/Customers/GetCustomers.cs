using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Domain.Customers;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Customers;

/// <summary>
/// العميل في القائمة. بياناته التجارية من الـ ERP (<see cref="SourceSystem"/> ووقت آخر مزامنة)، والموقع والشريحة والمنطقة
/// وإيقاف الآجل الميداني محلية.
/// </summary>
public sealed record CustomerListItem(
    Guid Id, string Code, string Name, CustomerSegment Segment, CustomerStatus Status,
    Guid BranchId, string? BranchName, Guid? TerritoryId, string? TerritoryName,
    Guid? CurrentRepId, string? CurrentRepName, string? Phone, string? City,
    decimal CreditLimit, int PaymentTermDays, string? PriceListName, bool HasLocation,
    decimal? Latitude, decimal? Longitude, DateTime CreatedAtUtc,
    decimal Balance = 0, decimal Overdue = 0, DateOnly? LastSale = null, string? ContactPerson = null,
    string? SourceSystem = null, DateTime? SyncedAtUtc = null, bool CreditHold = false);

/// <summary>
/// قائمة العملاء (FR-02) ضمن نطاق المستخدم بمرشح القاعدة: المندوب عملاءه، والمشرف فريقه، ومدير المبيعات فرعه، والإدارة
/// الشركة. الأسماء من الوحدات الأخرى (الفرع، المنطقة، قائمة الأسعار) والأرصدة تُجلب دفعة واحدة لصفحة القائمة عبر العقود.
/// </summary>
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
                b?.Balance ?? 0, b?.Overdue ?? 0, b?.LastSale, c.ContactPerson, c.SourceSystem, c.SyncedAtUtc, c.CreditHold);
        }).ToList();

        return new PagedResult<CustomerListItem>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}
