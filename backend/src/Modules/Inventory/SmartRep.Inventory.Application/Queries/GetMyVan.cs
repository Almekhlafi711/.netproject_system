using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

/// <summary>سيارة المندوب: رصيدها بالقيمة، وما في الطريق إليها بانتظار تأكيد استلامه.</summary>
public sealed record MyVan(LocationSummary? Van, IReadOnlyList<BalanceRow> Stock, IReadOnlyList<TransferResponse> Incoming);

public sealed record GetMyVanQuery : IQuery<MyVan>;

internal sealed class GetMyVanHandler(
    IInventoryDbContext db, ICurrentUser user, IQueryHandler<GetBalancesQuery, IReadOnlyList<BalanceRow>> balances,
    IQueryHandler<GetTransfersQuery, IReadOnlyList<TransferResponse>> transfers, ICatalogDirectory catalog)
    : IQueryHandler<GetMyVanQuery, MyVan>
{
    public async Task<Result<MyVan>> Handle(GetMyVanQuery query, CancellationToken cancellationToken)
    {
        var van = await db.Locations.AsNoTracking().FirstOrDefaultAsync(l => l.Kind == LocationKind.Van && l.RepId == user.UserId, cancellationToken);
        if (van is null)
        {
            return new MyVan(null, [], []);
        }

        var summary = (await LocationSummaries.LoadAsync(db, catalog, cancellationToken)).FirstOrDefault(l => l.Id == van.Id);
        var stock = await balances.Handle(new GetBalancesQuery(van.Id, false), cancellationToken);
        // ما ينتظر عدّ المندوب: في الطريق إليه، أو أُعيد إليه للعدّ بعد قرار المعتمد (F5.5)
        var inTransit = await transfers.Handle(new GetTransfersQuery(TransferStatus.InTransit), cancellationToken);
        var recount = await transfers.Handle(new GetTransfersQuery(TransferStatus.Recount), cancellationToken);
        return new MyVan(summary, stock.Value, inTransit.Value.Concat(recount.Value).Where(t => t.ToLocationId == van.Id).ToList());
    }
}
