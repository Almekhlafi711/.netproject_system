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

public sealed record CreateTransferCommand(Guid FromLocationId, Guid ToLocationId, IReadOnlyList<QtyLine> Lines, string? Notes) : ICommand<Guid>;

internal sealed class CreateTransferValidator : AbstractValidator<CreateTransferCommand>
{
    public CreateTransferValidator()
    {
        RuleFor(c => c.Lines).SetValidator(new LinesValidator());
        RuleFor(c => c.Notes).MaximumLength(500);
    }
}

/// <summary>تحويل يدوي بين موقعين (أو إرجاع من سيارة للمستودع): يخرج من المصدر فوراً ويبقى «في الطريق».</summary>
internal sealed class CreateTransferHandler(
    IInventoryDbContext db, InventoryAccess access, ProductResolver products, StockPoster poster, IDocumentNumbers numbers, IStockWrites writes,
    TimeProvider time)
    : ICommandHandler<CreateTransferCommand, Guid>
{
    /// <summary>الرصيد يُكتب في معاملة واحدة تُعاد كاملة عند تعارض متزامن على السطر نفسه (F5.4).</summary>
    public Task<Result<Guid>> Handle(CreateTransferCommand command, CancellationToken cancellationToken) =>
        writes.RunAsync(() => HandleOnceAsync(command, cancellationToken), cancellationToken);

    private async Task<Result<Guid>> HandleOnceAsync(CreateTransferCommand command, CancellationToken cancellationToken)
    {
        if (command.FromLocationId == command.ToLocationId)
        {
            return InventoryErrors.SameLocation;
        }

        var from = await db.Locations.FirstOrDefaultAsync(l => l.Id == command.FromLocationId && l.IsActive, cancellationToken);
        // الوجهة قد تكون خارج نطاق المرسل (سيارة فريق آخر)، لكنها يجب أن تكون في نفس الشركة والفرع
        var to = await db.Locations.IgnoreQueryFilters().FirstOrDefaultAsync(l => l.Id == command.ToLocationId && l.IsActive, cancellationToken);
        if (from is null || to is null || to.CompanyId != from.CompanyId || to.BranchId != from.BranchId)
        {
            return InventoryErrors.LocationNotFound;
        }

        if (from.Kind == LocationKind.Variance || to.Kind == LocationKind.Variance)
        {
            return InventoryErrors.VarianceLocation;
        }

        var lines = await products.ResolveAsync(command.Lines, cancellationToken);
        if (lines.IsFailure)
        {
            return lines.Error;
        }

        var kind = from.Kind == LocationKind.Van && to.Kind == LocationKind.Warehouse ? TransferKind.Return : TransferKind.Transfer;
        var now = time.GetUtcNow().UtcDateTime;
        var number = await numbers.NextAsync(kind == TransferKind.Return ? "RET" : "TRF", from.BranchId, cancellationToken);
        var transfer = StockTransfer.Dispatch(number, kind, from, to, lines.Value, access.Me, now, command.Notes, null);
        var doc = new DocumentRef(kind.ToString(), transfer.Id, number);
        foreach (var (product, qty) in lines.Value)
        {
            var posted = await poster.PostAsync(from, product, -qty, MovementType.TransferOut, doc, access.Me, now, cancellationToken);
            if (posted.IsFailure)
            {
                return posted.Error;
            }
        }

        db.Transfers.Add(transfer);
        await db.SaveChangesAsync(cancellationToken);
        return transfer.Id;
    }
}
