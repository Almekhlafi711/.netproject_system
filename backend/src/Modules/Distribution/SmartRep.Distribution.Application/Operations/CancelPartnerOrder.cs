using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

public sealed record CancelPartnerOrderCommand(Guid Id) : ICommand;

internal sealed class CancelPartnerOrderHandler(IDistributionDbContext db, DistributionAccess access) : ICommandHandler<CancelPartnerOrderCommand>
{
    public async Task<Result> Handle(CancelPartnerOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == command.Id, cancellationToken);
        if (order is null)
        {
            return Result.Failure(DistributionErrors.OrderNotFound);
        }

        // الإلغاء وسحب طلب الاعتماد في حفظ واحد (F2.2b)
        var cancelled = order.Cancel(access.Me);
        if (cancelled.IsFailure)
        {
            return cancelled;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
