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

public sealed record SettleVarianceCommand(Guid Id) : ICommand;

internal sealed class SettleVarianceHandler(IInventoryDbContext db, InventoryAccess access, TimeProvider time) : ICommandHandler<SettleVarianceCommand>
{
    public async Task<Result> Handle(SettleVarianceCommand command, CancellationToken cancellationToken)
    {
        var transfer = await db.Transfers.FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (transfer is null)
        {
            return Result.Failure(InventoryErrors.TransferNotFound);
        }

        var result = transfer.SettleVariance(access.Me, time.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}
