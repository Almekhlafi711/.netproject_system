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

public sealed record CancelRequestCommand(Guid Id) : ICommand;

internal sealed class CancelRequestHandler(IInventoryDbContext db, ICurrentUser user) : ICommandHandler<CancelRequestCommand>
{
    public async Task<Result> Handle(CancelRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await db.Requests.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (request is null)
        {
            return Result.Failure(InventoryErrors.RequestNotFound);
        }

        var result = request.Cancel(user.UserId);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}
