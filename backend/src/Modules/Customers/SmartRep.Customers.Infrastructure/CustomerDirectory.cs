using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Customers.Domain.Customers;
using SmartRep.Customers.Infrastructure.Persistence;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.Customers.Infrastructure;

/// <summary>تنفيذ عقد <see cref="ICustomerDirectory"/> للوحدات الأخرى (مرشح النطاق مفعّل).</summary>
internal sealed class CustomerDirectory(CustomersDbContext db) : ICustomerDirectory
{
    public async Task<IReadOnlyList<DirectoryCustomer>> GetCustomersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0 ? [] : await Project(db.Customers.AsNoTracking().Where(c => ids.Contains(c.Id))).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DirectoryCustomer>> GetRepCustomersAsync(Guid repId, CancellationToken cancellationToken) =>
        await Project(db.Customers.AsNoTracking().Where(c => c.CurrentRepId == repId && c.Status == CustomerStatus.Active).OrderBy(c => c.Code))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DirectorySalesProfile>> GetSalesProfilesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0
            ? []
            : await db.Customers.AsNoTracking().Where(c => ids.Contains(c.Id))
                .Select(c => new DirectorySalesProfile(
                    c.Id, c.Code, c.Name, c.Segment.ToString(), c.CompanyId, c.BranchId, c.PriceListId, c.CreditLimit, c.PaymentTermDays,
                    c.CurrentRepId, c.CurrentRepName, c.CurrentTeamId, c.Status == CustomerStatus.Active, c.Phone, c.Address, c.TaxNumber,
                    c.CreditHold, c.CreditHoldReason, c.ExternalId))
                .ToListAsync(cancellationToken);

    public Task<DirectorySalesProfile?> GetSalesProfileForDecisionAsync(Guid id, CancellationToken cancellationToken) =>
        db.Customers.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking().Where(c => c.Id == id)
            .Select(c => new DirectorySalesProfile(
                c.Id, c.Code, c.Name, c.Segment.ToString(), c.CompanyId, c.BranchId, c.PriceListId, c.CreditLimit, c.PaymentTermDays,
                c.CurrentRepId, c.CurrentRepName, c.CurrentTeamId, c.Status == CustomerStatus.Active, c.Phone, c.Address, c.TaxNumber,
                c.CreditHold, c.CreditHoldReason, c.ExternalId))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<string, Guid>> GetIdsByExternalIdAsync(
        Guid companyId, IReadOnlyCollection<string> externalIds, CancellationToken cancellationToken) =>
        externalIds.Count == 0
            ? new Dictionary<string, Guid>(StringComparer.Ordinal)
            : await db.Customers.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
                .Where(c => c.CompanyId == companyId && c.SourceSystem == SourceSystems.Crm && externalIds.Contains(c.ExternalId!))
                .ToDictionaryAsync(c => c.ExternalId!, c => c.Id, StringComparer.Ordinal, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, Guid?>> GetTerritoriesAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken) =>
        customerIds.Count == 0
            ? new Dictionary<Guid, Guid?>()
            : await db.Customers.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
                .Where(c => customerIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => c.TerritoryId, cancellationToken);

    public async Task<IReadOnlyList<DirectoryPartner>> GetPartnersAsync(IReadOnlyCollection<Guid>? ids, CancellationToken cancellationToken)
    {
        var query = db.Partners.AsNoTracking().Include(p => p.Tiers).AsQueryable();
        if (ids is not null)
        {
            query = query.Where(p => ids.Contains(p.Id));
        }

        var partners = await query.OrderBy(p => p.Code).ToListAsync(cancellationToken);
        return partners.Select(p => new DirectoryPartner(
            p.Id, p.CompanyId, p.BranchId, p.Code, p.Name, p.Kind.ToString(), p.TerritoryId, p.TradeDiscountPercent, p.PaymentTermDays,
            p.CreditLimit, p.IsActive, p.ContractStart, p.ContractEnd,
            p.Tiers.OrderBy(t => t.MinQuantity).Select(t => new DirectoryIncentiveTier(t.MinQuantity, t.BonusPercent)).ToList(),
            p.CreditHold, p.CreditHoldReason)).ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, int>> GetRepCustomerCountsAsync(IReadOnlyCollection<Guid> repIds, CancellationToken cancellationToken) =>
        repIds.Count == 0
            ? new Dictionary<Guid, int>()
            : await db.Customers.AsNoTracking()
                .Where(c => c.CurrentRepId != null && repIds.Contains(c.CurrentRepId.Value) && c.Status == CustomerStatus.Active)
                .GroupBy(c => c.CurrentRepId!.Value)
                .ToDictionaryAsync(g => g.Key, g => g.Count(), cancellationToken);

    private static IQueryable<DirectoryCustomer> Project(IQueryable<Customer> customers) =>
        customers.Select(c => new DirectoryCustomer(
            c.Id, c.Code, c.Name, c.Segment.ToString(), c.BranchId, c.TerritoryId, c.CurrentRepId,
            c.Status == CustomerStatus.Active, c.Latitude, c.Longitude, c.Address, c.GeofenceMeters));
}

/// <summary>
/// تنفيذ <see cref="ICommercialControl"/>: تجميد البيع الآجل ورفعه تنفيذاً لتوصية معتمدة (FR-31). المعرّفات تأتي من
/// توصية اعتمدها المخوَّل، فلا يُشترط نطاق المستخدم الحالي؛ والحفظ يمر بمعترض التدقيق كأي تعديل.
/// </summary>
internal sealed class CommercialControl(CustomersDbContext db, TimeProvider time) : ICommercialControl
{
    public async Task<bool> SetPartnerTradeDiscountAsync(Guid partnerId, decimal percent, CancellationToken cancellationToken)
    {
        var partner = await db.Partners.IgnoreQueryFilters([QueryFilters.DataScope]).FirstOrDefaultAsync(p => p.Id == partnerId, cancellationToken);
        if (partner is null)
        {
            return false;
        }

        partner.AdjustTradeDiscount(percent);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<int> SetCustomersCreditHoldAsync(IReadOnlyCollection<Guid> customerIds, bool hold, string reason, CancellationToken cancellationToken)
    {
        var customers = await db.Customers.IgnoreQueryFilters([QueryFilters.DataScope]).Where(c => customerIds.Contains(c.Id)).ToListAsync(cancellationToken);
        var now = time.GetUtcNow().UtcDateTime;
        foreach (var c in customers)
        {
            if (hold)
            {
                c.HoldCredit(reason, now);
            }
            else
            {
                c.ReleaseCredit();
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return customers.Count;
    }

    public async Task<bool> SetPartnerCreditHoldAsync(Guid partnerId, bool hold, string reason, CancellationToken cancellationToken)
    {
        var partner = await db.Partners.IgnoreQueryFilters([QueryFilters.DataScope]).FirstOrDefaultAsync(p => p.Id == partnerId, cancellationToken);
        if (partner is null)
        {
            return false;
        }

        if (hold)
        {
            partner.HoldCredit(reason, time.GetUtcNow().UtcDateTime);
        }
        else
        {
            partner.ReleaseCredit();
        }

        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
