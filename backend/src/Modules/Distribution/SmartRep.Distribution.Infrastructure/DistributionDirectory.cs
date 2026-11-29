using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Distribution.Domain.Operations;
using SmartRep.Distribution.Domain.Orders;
using SmartRep.Distribution.Infrastructure.Persistence;

namespace SmartRep.Distribution.Infrastructure;

/// <summary>تنفيذ <see cref="IDistributionDirectory"/>: يعيد بناء أحداث المستندات المرحّلة بنفس دوال الترحيل.</summary>
internal sealed class DistributionDirectory(DistributionDbContext db) : IDistributionDirectory
{
    public async Task<IReadOnlyList<OpenCreditDocument>> GetOpenCreditDocumentsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Orders.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(o => o.CompanyId == companyId && o.Status == PartnerOrderStatus.Posted && o.Balance > 0)
            .Select(o => new OpenCreditDocument(o.Id, o.OrderDate, o.DueDate, o.Balance))
            .ToListAsync(cancellationToken);

    public async Task<ChannelFacts> GetFactsAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var orders = await db.Orders.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking().Include(o => o.Lines)
            .Where(o => o.CompanyId == companyId && o.Status == PartnerOrderStatus.Posted)
            .OrderBy(o => o.OrderDate).ThenBy(o => o.Number)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        var byId = orders.ToDictionary(o => o.Id);

        var returns = await db.Returns.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking().Include(r => r.Lines)
            .Where(r => r.CompanyId == companyId).OrderBy(r => r.ReturnDate).ThenBy(r => r.Number).ToListAsync(cancellationToken);
        var receipts = await db.Receipts.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking().Include(r => r.Allocations)
            .Where(r => r.CompanyId == companyId).OrderBy(r => r.ReceiptDate).ThenBy(r => r.Number).ToListAsync(cancellationToken);
        var shipments = await db.Shipments.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(s => s.CompanyId == companyId).OrderBy(s => s.ShipDate).ToListAsync(cancellationToken);
        var campaigns = await db.Campaigns.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(c => c.CompanyId == companyId).OrderBy(c => c.StartDate).ToListAsync(cancellationToken);

        return new ChannelFacts(
            orders.Select(o => o.PostedFact()).ToList(),
            returns.Where(r => byId.ContainsKey(r.OrderId)).Select(r => r.PostedFact(byId[r.OrderId])).ToList(),
            receipts.Select(r => PartnerReceipt.CollectionFact(r, r.Allocations.Where(a => byId.ContainsKey(a.OrderId)).Select(a => (byId[a.OrderId], a.Amount))))
                .Where(f => f.Allocations.Count > 0).ToList(),
            shipments.Select(s => s.RecordedFact()).ToList(),
            campaigns.Select(c => c.RecordedFact()).ToList());
    }
}
