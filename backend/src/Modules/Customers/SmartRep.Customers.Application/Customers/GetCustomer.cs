using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Domain;
using SmartRep.Customers.Domain.Customers;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Customers;

public sealed record AssignmentResponse(
    Guid Id, Guid RepId, string RepName, DateOnly ValidFrom, DateOnly? ValidTo, bool IsCurrent,
    DebtResponsibility? DebtResponsibility, string? Reason, string? PreviousRepName, string AssignedByName, DateTime AssignedAtUtc);

/// <summary>
/// ملف العميل الكامل: ما يملكه الـ ERP (الأسماء والاتصال والضريبة والحد والأجل وقائمة الأسعار والفرع والحالة، مع المصدر ووقت
/// آخر مزامنة)، وما تملكه المنصة (الشريحة والمنطقة والموقع ونطاقه والملاحظات وإيقاف الآجل الميداني)، وتاريخ الإسناد، وبدء
/// التعامل مع الشركة ومن أين جاء السجل (F3.14).
/// </summary>
public sealed record CustomerDetail(
    Guid Id, string Code, string Name, string? LegalName, CustomerSegment Segment, CustomerStatus Status, string? StatusReason,
    Guid BranchId, string? BranchName, Guid? TerritoryId, string? TerritoryName,
    string? ContactPerson, string? Phone, string? City, string? Address,
    decimal? Latitude, decimal? Longitude, int? GeofenceMeters, string? TaxNumber, string? CommercialRegister, string? Notes,
    decimal CreditLimit, int PaymentTermDays, Guid? PriceListId, string? PriceListName,
    Guid? CurrentRepId, string? CurrentRepName, Guid? SourceProspectId,
    DateTime CreatedAtUtc, DateTime? ModifiedAtUtc, IReadOnlyList<AssignmentResponse> Assignments,
    string? SourceSystem, DateTime? SyncedAtUtc, bool CreditHold, string? CreditHoldReason, DateTime? CreditHoldAtUtc,
    DateOnly? CustomerSince, CustomerOrigin Origin);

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
            c.CurrentRepId, c.CurrentRepName, c.SourceProspectId, c.CreatedAtUtc, c.ModifiedAtUtc, assignments,
            c.SourceSystem, c.SyncedAtUtc, c.CreditHold, c.CreditHoldReason, c.CreditHoldAtUtc, c.CustomerSince, c.Origin);
    }
}
