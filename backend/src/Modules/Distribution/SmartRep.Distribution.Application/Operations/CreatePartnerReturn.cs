using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain;
using SmartRep.Distribution.Domain.Operations;
using SmartRep.Distribution.Domain.Orders;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

public sealed record ReturnLineRequest(Guid ProductId, decimal Quantity, bool Sound);

public sealed record CreatePartnerReturnCommand(Guid OrderId, IReadOnlyList<ReturnLineRequest> Lines, string Reason) : ICommand<Guid>;

internal sealed class CreatePartnerReturnValidator : AbstractValidator<CreatePartnerReturnCommand>
{
    public CreatePartnerReturnValidator()
    {
        RuleFor(c => c.Lines).NotEmpty();
        RuleFor(c => c.Reason).NotEmpty().WithMessage("سبب المرتجع مطلوب.").MaximumLength(300);
    }
}

/// <summary>مرتجع شريك: بقيمة الطلبية الأصلية، يخفّض مستحقها، والسليم يعود للمستودع في المعاملة نفسها.</summary>
internal sealed class CreatePartnerReturnHandler(
    IDistributionDbContext db, IDistributionUnitOfWork uow, IWarehouseStock stock, DistributionAccess access, DistributionClock clock)
    : ICommandHandler<CreatePartnerReturnCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreatePartnerReturnCommand command, CancellationToken cancellationToken)
    {
        var me = access.Me;
        return await uow.InTransactionAsync(async transaction =>
        {
            var order = await db.Orders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == command.OrderId, cancellationToken);
            if (order is null)
            {
                return DistributionErrors.OrderNotFound;
            }

            if (order.Status != PartnerOrderStatus.Posted)
            {
                return DistributionErrors.OrderNotPosted;
            }

            var number = await uow.NextNumberAsync("PRT", order.BranchId, cancellationToken);
            var created = PartnerReturn.Create(
                number, order, command.Lines.Select(l => new PartnerReturnLineInput(l.ProductId, l.Quantity, l.Sound)).ToList(), command.Reason, clock.Today, me);
            if (created.IsFailure)
            {
                return created.Error;
            }

            var ret = created.Value;
            var sound = ret.Lines.Where(l => l.Sound).Select(l => new WarehouseStockLine(l.ProductId, l.ProductCode, l.ProductName, l.Quantity, l.UnitCost)).ToList();
            if (sound.Count > 0)
            {
                var received = await stock.PostAsync(
                    new WarehouseStockPosting(order.WarehouseId, false, "PartnerReturn", ret.Id, number, sound, me.Id, me.Name), transaction, cancellationToken);
                if (received.IsFailure)
                {
                    return received.Error;
                }
            }

            db.Returns.Add(ret);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(ret.Id);
        }, cancellationToken);
    }
}
