using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

public sealed record TransferResponse(
    Guid Id, string Number, TransferKind Kind, TransferStatus Status, Guid FromLocationId, string FromName, Guid ToLocationId, string ToName,
    string DispatchedByName, DateTime DispatchedAtUtc, string? ReceivedByName, DateTime? ReceivedAtUtc, string? ReceiveNote,
    string? SettledByName, [property: CostData] decimal Value, decimal Variance, string? Notes, bool CanReceive, int Round, Guid? VarianceId, IReadOnlyList<DocLine> Lines);

public sealed record GetTransfersQuery(TransferStatus? Status) : IQuery<IReadOnlyList<TransferResponse>>;

internal sealed class GetTransfersHandler(IInventoryDbContext db, ICurrentUser user) : IQueryHandler<GetTransfersQuery, IReadOnlyList<TransferResponse>>
{
    public async Task<Result<IReadOnlyList<TransferResponse>>> Handle(GetTransfersQuery query, CancellationToken cancellationToken)
    {
        var transfers = db.Transfers.AsNoTracking().Include(t => t.Lines).AsQueryable();
        if (query.Status is { } status)
        {
            transfers = transfers.Where(t => t.Status == status);
        }

        var rows = await transfers.OrderBy(t => t.Status).ThenByDescending(t => t.DispatchedAtUtc).Take(200).ToListAsync(cancellationToken);
        var vans = await db.Locations.IgnoreQueryFilters().AsNoTracking()
            .Where(l => l.Kind == LocationKind.Van).Select(l => new { l.Id, l.RepId }).ToDictionaryAsync(l => l.Id, l => l.RepId, cancellationToken);
        var nonRep = user.Scope.Level is ScopeLevel.Warehouse or ScopeLevel.Branch or ScopeLevel.Company;
        var ids = rows.Select(t => t.Id).ToList();
        var variances = (await db.Variances.IgnoreQueryFilters([SmartRep.Application.Abstractions.Data.QueryFilters.DataScope]).AsNoTracking()
                .Where(v => ids.Contains(v.TransferId)).Select(v => new { v.TransferId, v.Round, v.Id }).ToListAsync(cancellationToken))
            .GroupBy(v => v.TransferId).ToDictionary(g => g.Key, g => g.MaxBy(v => v.Round)!.Id);

        return rows.Select(t => new TransferResponse(
            t.Id, t.Number, t.Kind, t.Status, t.FromLocationId, t.FromName, t.ToLocationId, t.ToName, t.DispatchedByName, t.DispatchedAtUtc,
            t.ReceivedByName, t.ReceivedAtUtc, t.ReceiveNote, t.SettledByName,
            Math.Round(t.Lines.Sum(l => l.Dispatched * l.UnitCost), 0), t.VarianceQuantity, t.Notes,
            t.Status is TransferStatus.InTransit or TransferStatus.Recount && user.HasPermission(Permissions.Inventory.ReceiptConfirm)
                && (vans.TryGetValue(t.ToLocationId, out var rep) ? rep == user.UserId : nonRep),
            t.Round, variances.TryGetValue(t.Id, out var variance) ? variance : null,
            t.Lines.Select(l => new DocLine(l.ProductId, l.ProductCode, l.ProductName, l.Dispatched, l.Received, l.UnitCost, null, null)).ToList()))
            .ToList();
    }
}
