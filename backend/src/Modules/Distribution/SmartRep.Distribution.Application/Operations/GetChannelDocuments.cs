using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

public sealed record PartnerReceiptRow(Guid Id, string Number, Guid PartnerId, string PartnerName, DateOnly Date, decimal Amount, string Method, string? Reference, string Orders, string RecordedByName);

public sealed record PartnerReturnRow(Guid Id, string Number, Guid PartnerId, string PartnerName, Guid OrderId, string OrderNumber, DateOnly Date, decimal Total, string Reason, int Lines, int SoundLines);

public sealed record ShipmentRow(Guid Id, string Number, Guid PartnerId, string PartnerName, DateOnly Date, string Carrier, decimal Cost, string OrderNumbers, string? Notes);

public sealed record CampaignRow(Guid Id, string Number, Guid PartnerId, string PartnerName, string Name, DateOnly Start, DateOnly End, int Days, decimal Cost, string? Description, string State);

public sealed record ChannelDocuments(IReadOnlyList<PartnerReceiptRow> Receipts, IReadOnlyList<PartnerReturnRow> Returns, IReadOnlyList<ShipmentRow> Shipments, IReadOnlyList<CampaignRow> Campaigns);

/// <summary>سندات القبض والمرتجعات والشحنات والحملات (آخر 300 من كل نوع، أو لشريك محدد).</summary>
public sealed record GetChannelDocumentsQuery(Guid? PartnerId) : IQuery<ChannelDocuments>;

internal sealed class GetChannelDocumentsHandler(IDistributionDbContext db, DistributionClock clock) : IQueryHandler<GetChannelDocumentsQuery, ChannelDocuments>
{
    public async Task<Result<ChannelDocuments>> Handle(GetChannelDocumentsQuery query, CancellationToken cancellationToken)
    {
        var pid = query.PartnerId;
        var today = clock.Today;
        var receipts = await db.Receipts.AsNoTracking().Where(r => pid == null || r.PartnerId == pid)
            .OrderByDescending(r => r.ReceiptDate).ThenByDescending(r => r.Number).Take(300)
            .Select(r => new PartnerReceiptRow(r.Id, r.Number, r.PartnerId, r.PartnerName, r.ReceiptDate, r.Amount, r.Method, r.Reference,
                string.Join("، ", r.Allocations.Select(a => a.OrderNumber)), r.RecordedByName))
            .ToListAsync(cancellationToken);
        var returns = await db.Returns.AsNoTracking().Where(r => pid == null || r.PartnerId == pid)
            .OrderByDescending(r => r.ReturnDate).ThenByDescending(r => r.Number).Take(300)
            .Select(r => new PartnerReturnRow(r.Id, r.Number, r.PartnerId, r.PartnerName, r.OrderId, r.OrderNumber, r.ReturnDate, r.Total, r.Reason, r.Lines.Count, r.Lines.Count(l => l.Sound)))
            .ToListAsync(cancellationToken);
        var shipments = await db.Shipments.AsNoTracking().Where(s => pid == null || s.PartnerId == pid)
            .OrderByDescending(s => s.ShipDate).ThenByDescending(s => s.Number).Take(300)
            .Select(s => new ShipmentRow(s.Id, s.Number, s.PartnerId, s.PartnerName, s.ShipDate, s.Carrier, s.Cost, s.OrderNumbers, s.Notes))
            .ToListAsync(cancellationToken);
        var campaigns = await db.Campaigns.AsNoTracking().Where(c => pid == null || c.PartnerId == pid)
            .OrderByDescending(c => c.StartDate).Take(300)
            .ToListAsync(cancellationToken);
        return new ChannelDocuments(receipts, returns, shipments, campaigns.Select(c => new CampaignRow(
            c.Id, c.Number, c.PartnerId, c.PartnerName, c.Name, c.StartDate, c.EndDate, c.Days, c.Cost, c.Description,
            today < c.StartDate ? "Planned" : today > c.EndDate ? "Ended" : "Active")).ToList());
    }
}
