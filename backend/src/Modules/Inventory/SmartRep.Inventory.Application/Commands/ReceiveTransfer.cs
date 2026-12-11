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

public sealed record ReceiveTransferCommand(Guid Id, IReadOnlyList<QtyLine>? Lines, string? Note) : ICommand<TransferStatus>;

internal sealed class ReceiveTransferValidator : AbstractValidator<ReceiveTransferCommand>
{
    public ReceiveTransferValidator() => RuleFor(c => c.Note).MaximumLength(500);
}

/// <summary>تأكيد الاستلام في الوجهة: يُدخل المستلم فعلاً، والنقص يبقى فرقاً بانتظار اعتماد شخص آخر.</summary>
internal sealed class ReceiveTransferHandler(
    IInventoryDbContext db, InventoryAccess access, StockPoster poster, IStockWrites writes, TimeProvider time)
    : ICommandHandler<ReceiveTransferCommand, TransferStatus>
{
    /// <summary>الرصيد يُكتب في معاملة واحدة تُعاد كاملة عند تعارض متزامن على السطر نفسه (F5.4).</summary>
    public Task<Result<TransferStatus>> Handle(ReceiveTransferCommand command, CancellationToken cancellationToken) =>
        writes.RunAsync(() => HandleOnceAsync(command, cancellationToken), cancellationToken);

    private async Task<Result<TransferStatus>> HandleOnceAsync(ReceiveTransferCommand command, CancellationToken cancellationToken)
    {
        var transfer = await db.Transfers.Include(t => t.Lines).FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (transfer is null)
        {
            return InventoryErrors.TransferNotFound;
        }

        var to = await db.Locations.IgnoreQueryFilters().FirstAsync(l => l.Id == transfer.ToLocationId, cancellationToken);
        if (!access.CanReceiveInto(to))
        {
            return InventoryErrors.NotReceiver;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var received = command.Lines?.ToDictionary(l => l.ProductId, l => l.Quantity) ?? [];
        var result = transfer.Receive(received, access.Me, now, command.Note);
        if (result.IsFailure)
        {
            return result.Error;
        }

        var doc = new DocumentRef(transfer.Kind.ToString(), transfer.Id, transfer.Number);
        foreach (var line in transfer.Lines.Where(l => l.Received > 0))
        {
            var posted = await poster.PostAsync(to, line.Product, line.Received!.Value, MovementType.TransferIn, doc, access.Me, now, cancellationToken);
            if (posted.IsFailure)
            {
                return posted.Error;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return transfer.Status;
    }
}
