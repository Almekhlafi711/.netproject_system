using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Application.Shared;
using SmartRep.Inventory.Domain;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

/// <summary>
/// تحميل طلب المندوب: أمين المستودع يحدد الكميات المحمّلة فعلاً (حتى المطلوبة ومتاح المستودع)،
/// فتخرج من المستودع وتصبح «في الطريق» حتى يؤكد المندوب استلامها في سيارته.
/// </summary>
public sealed record LoadRequestCommand(Guid RequestId, IReadOnlyList<QtyLine>? Lines, string? Notes) : ICommand<Guid>;

internal sealed class LoadRequestHandler(
    IInventoryDbContext db, InventoryAccess access, StockPoster poster, IDocumentNumbers numbers, IStockWrites writes, TimeProvider time)
    : ICommandHandler<LoadRequestCommand, Guid>
{
    /// <summary>الرصيد يُكتب في معاملة واحدة تُعاد كاملة عند تعارض متزامن على السطر نفسه (F5.4).</summary>
    public Task<Result<Guid>> Handle(LoadRequestCommand command, CancellationToken cancellationToken) =>
        writes.RunAsync(() => HandleOnceAsync(command, cancellationToken), cancellationToken);

    private async Task<Result<Guid>> HandleOnceAsync(LoadRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await db.Requests.Include(r => r.Lines).FirstOrDefaultAsync(r => r.Id == command.RequestId, cancellationToken);
        if (request is null)
        {
            return InventoryErrors.RequestNotFound;
        }

        var warehouse = await db.Locations.FirstOrDefaultAsync(l => l.Id == request.WarehouseId, cancellationToken);
        var van = await db.Locations.FirstOrDefaultAsync(l => l.Id == request.VanId, cancellationToken);
        if (warehouse is null || van is null)
        {
            return InventoryErrors.LocationNotFound;
        }

        // الكمية المحمّلة: ما حدده أمين المستودع، أو المطلوب كاملاً، ولا تتجاوز المطلوب
        var overrides = command.Lines?.ToDictionary(l => l.ProductId, l => l.Quantity) ?? [];
        var lines = request.Lines
            .Select(l => (Product: new ProductRef(l.ProductId, l.ProductCode, l.ProductName, l.UnitCost), Quantity: Math.Min(l.Quantity, overrides.GetValueOrDefault(l.ProductId, l.Quantity))))
            .Where(l => l.Quantity > 0)
            .ToList();
        if (lines.Count == 0)
        {
            return InventoryErrors.EmptyLines;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var number = await numbers.NextAsync("LOD", request.BranchId, cancellationToken);
        var transfer = StockTransfer.Dispatch(number, TransferKind.Loading, warehouse, van, lines, access.Me, now, command.Notes, request.Id);
        var doc = new DocumentRef("Loading", transfer.Id, number);
        foreach (var (product, qty) in lines)
        {
            var posted = await poster.PostAsync(warehouse, product, -qty, MovementType.TransferOut, doc, access.Me, now, cancellationToken);
            if (posted.IsFailure)
            {
                return posted.Error;
            }
        }

        var marked = request.MarkLoaded(transfer.Id, access.Me, now);
        if (marked.IsFailure)
        {
            return marked.Error;
        }

        db.Transfers.Add(transfer);
        await db.SaveChangesAsync(cancellationToken);
        return transfer.Id;
    }
}
