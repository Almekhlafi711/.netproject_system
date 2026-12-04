using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain;
using SmartRep.Distribution.Domain.Orders;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

// تسجيل طلبية شريك (FR-15، UC-32): ضمن الحد والربح تُرحَّل وتُصرف فوراً، وإلا تطلب اعتمادها في معاملتها.

public sealed record CreatePartnerOrderCommand(Guid PartnerId, IReadOnlyList<OrderLineRequest> Lines, string? Notes) : ICommand<OrderResult>;

internal sealed class CreatePartnerOrderValidator : AbstractValidator<CreatePartnerOrderCommand>
{
    public CreatePartnerOrderValidator()
    {
        RuleFor(c => c.PartnerId).NotEmpty();
        RuleFor(c => c.Lines).NotEmpty().WithMessage("أضف صنفاً واحداً على الأقل.");
        RuleForEach(c => c.Lines).Must(l => l.Quantity > 0 && l.Quantity <= 1_000_000).WithMessage("الكمية يجب أن تكون موجبة.");
        RuleFor(c => c.Notes).MaximumLength(500);
    }
}

/// <summary>
/// طلبية موزع/وكيل: تسعير بقائمة الأسعار الافتراضية وخصم الشريك التجاري، وصرف من مستودع فرعه.
/// تجاوز الحد الائتماني (الرصيد المفتوح + الطلبية) يوقفها بلا رقم ولا صرف ويرفعها لدورة الاعتماد (BR-06).
/// </summary>
internal sealed class CreatePartnerOrderHandler(
    IDistributionDbContext db, IDistributionUnitOfWork uow, PartnerProfiles partners, ICatalogDirectory catalog, IWarehouseStock stock,
    IProfitPreview profit, DistributionAccess access, DistributionClock clock) : ICommandHandler<CreatePartnerOrderCommand, OrderResult>
{
    public async Task<Result<OrderResult>> Handle(CreatePartnerOrderCommand command, CancellationToken cancellationToken)
    {
        var partner = await partners.GetAsync(command.PartnerId, clock.Today, true, cancellationToken);
        if (partner.IsFailure)
        {
            return partner.Error;
        }

        var p = partner.Value;
        var warehouse = await stock.GetBranchWarehouseAsync(p.BranchId, cancellationToken);
        if (warehouse is null)
        {
            return DistributionErrors.NoWarehouse;
        }

        var priced = await OrderPricing.PriceAsync(catalog, command.Lines, clock.Today, cancellationToken);
        if (priced.IsFailure)
        {
            return priced.Error;
        }

        // الرصيد المتاح في المستودع يُتحقق منه قبل البدء (والترحيل يتحقق مرة أخرى داخل المعاملة)
        var balances = await stock.GetBalancesAsync(warehouse.Id, cancellationToken);
        foreach (var line in priced.Value)
        {
            var available = balances.GetValueOrDefault(line.ProductId);
            if (available < line.Quantity)
            {
                return DistributionErrors.InsufficientStock(line.Name, available);
            }
        }

        var me = access.Me;

        // FR-30: صافي ربح الطلبية قبل التوريد بالمحرك نفسه؛ الخاسرة تُوقف بلا رقم ولا صرف حتى تقرر الإدارة
        var dry = PartnerOrder.Create(p, warehouse.Id, priced.Value, 0, clock.Today, me, command.Notes);
        if (dry.IsFailure)
        {
            return dry.Error;
        }

        var preview = await OrderPreviewing.PreviewAsync(profit, dry.Value, p, cancellationToken);
        var result = await uow.InTransactionAsync(async transaction =>
        {
            var open = await db.Orders.Where(o => o.PartnerId == p.Id && o.Status == PartnerOrderStatus.Posted).SumAsync(o => (decimal?)o.Balance, cancellationToken) ?? 0;
            var created = PartnerOrder.Create(p, warehouse.Id, priced.Value, open, clock.Today, me, command.Notes, expectedNetProfit: preview.NetProfit);
            if (created.IsFailure)
            {
                return created.Error;
            }

            var order = created.Value;
            db.Orders.Add(order);
            if (order.Status == PartnerOrderStatus.Posted)
            {
                var posted = await OrderPosting.PostAsync(order, transaction, uow, stock, me, clock, null, null, cancellationToken);
                if (posted.IsFailure)
                {
                    return posted.Error;
                }
            }
            else
            {
                // موقوفة (حد، إيقاف ائتمان، خسارة): تطلب اعتمادها في معاملتها، فتُحفظ مع طلبها أو لا تُحفظ (F2.2b)
                var overLimit = !p.CreditHold && p.CreditLimit > 0 && order.ExposureAtCreation > p.CreditLimit;
                order.RequestApproval(new ApprovalRequestedEvent(
                    ApprovalTypes.PartnerOrder, order.Id, $"طلبية {order.PartnerName}{(preview.Loss ? " (خاسرة)" : string.Empty)}", null,
                    string.Join(" · ", OrderPreviewing.Reasons(p, order.ExposureAtCreation, preview)),
                    p.CreditHold ? order.Total : overLimit ? order.ExposureAtCreation - p.CreditLimit : -preview.NetProfit,
                    order.Total, order.CompanyId, order.BranchId, null, me.Id, me.Name));
            }

            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(order);
        }, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error;
        }

        var o = result.Value;
        return new OrderResult(o.Id, o.Number, o.Status.ToString(), o.Total, o.ExposureAtCreation, p.CreditLimit);
    }
}
