using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain;
using SmartRep.Distribution.Domain.Operations;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

public sealed record RecordShipmentCommand(IReadOnlyList<Guid> OrderIds, DateOnly? Date, string Carrier, decimal Cost, string? Notes) : ICommand<Guid>;

internal sealed class RecordShipmentValidator : AbstractValidator<RecordShipmentCommand>
{
    public RecordShipmentValidator()
    {
        RuleFor(c => c.OrderIds).NotEmpty().WithMessage("حدد طلبية واحدة على الأقل.");
        RuleFor(c => c.Carrier).NotEmpty().WithMessage("الناقل مطلوب.").MaximumLength(120);
        RuleFor(c => c.Cost).GreaterThan(0).WithMessage("تكلفة الشحنة يجب أن تكون موجبة.");
        RuleFor(c => c.Notes).MaximumLength(300);
    }
}

/// <summary>شحنة نقل: تكلفتها (نقل وتحميل وتفريغ) تُحمَّل على الطلبيات التي نقلتها بنسبة قيمتها (الجدول 3-5).</summary>
internal sealed class RecordShipmentHandler(IDistributionDbContext db, IDistributionUnitOfWork uow, DistributionAccess access, DistributionClock clock)
    : ICommandHandler<RecordShipmentCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RecordShipmentCommand command, CancellationToken cancellationToken) =>
        await uow.InTransactionAsync(async _ =>
        {
            var orders = await db.Orders.Where(o => command.OrderIds.Contains(o.Id)).ToListAsync(cancellationToken);
            if (orders.Count != command.OrderIds.Distinct().Count())
            {
                return DistributionErrors.ShipmentNeedsOrders;
            }

            var number = await uow.NextNumberAsync("SHP", orders[0].BranchId, cancellationToken);
            var created = Shipment.Create(number, orders, command.Date ?? clock.Today, command.Carrier, command.Cost, command.Notes, access.Me);
            if (created.IsFailure)
            {
                return created.Error;
            }

            db.Shipments.Add(created.Value);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(created.Value.Id);
        }, cancellationToken);
}
