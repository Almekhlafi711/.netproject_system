using System.Data.Common;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain;
using SmartRep.Distribution.Domain.Operations;
using SmartRep.Distribution.Domain.Orders;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

// ============================================================================
// عمليات قناة الموزعين والوكلاء (FR-15، UC-32): يسجلها مدير المبيعات (الشركاء لا يدخلون النظام في هذا الإصدار،
// القسم 1.4.2). كل مستند برقم رسمي متسلسل (FR-09)، والطلبية تُصرف من المستودع في معاملة الترحيل نفسها.
// ============================================================================

public sealed record OrderLineRequest(Guid ProductId, decimal Quantity);

public sealed record OrderResult(Guid Id, string? Number, string Status, decimal Total, decimal Exposure, decimal CreditLimit);

public sealed record CreatePartnerOrderCommand(Guid PartnerId, IReadOnlyList<OrderLineRequest> Lines, string? Notes) : ICommand<OrderResult>;

/// <summary>معاينة الطلبية قبل إدخالها: صافي ربحها المتوقع ووضعها الائتماني، وهل ستحتاج اعتماداً ولماذا.</summary>
public sealed record PreviewPartnerOrderQuery(Guid PartnerId, IReadOnlyList<OrderLineRequest> Lines) : IQuery<OrderPreview>;

public sealed record OrderPreview(
    OrderProfitPreview Profit, decimal Total, decimal OpenBalance, decimal Exposure, decimal CreditLimit, bool CreditHold, bool NeedsApproval, IReadOnlyList<string> Reasons);

/// <summary>أسطر الطلبية بالشكل الذي تحتاجه معاينة الربحية (من الطلبية المسعّرة نفسها، فلا يختلف رقم).</summary>
internal static class OrderPreviewing
{
    public static async Task<OrderProfitPreview> PreviewAsync(IProfitPreview profit, PartnerOrder order, PartnerSnapshot partner, CancellationToken cancellationToken) =>
        await profit.PreviewPartnerOrderAsync(new PartnerOrderPreviewRequest(
            partner.CompanyId, partner.Id, order.OrderDate, order.TermDays, order.Total,
            order.Lines.Select(l => new PreviewLine(l.ProductId, l.ProductName, l.Category, l.Quantity, l.Gross, l.TradeDiscount, l.Net, l.CostAmount)).ToList(),
            partner.Tiers), cancellationToken);

    public static List<string> Reasons(PartnerSnapshot partner, decimal exposure, OrderProfitPreview profit)
    {
        var reasons = new List<string>();
        if (partner.CreditHold)
        {
            reasons.Add($"ائتمان الشريك مجمَّد بتوصية معتمدة (FR-31): الرصيد المفتوح مع الطلبية {exposure:N0}");
        }
        else if (partner.CreditLimit > 0 && exposure > partner.CreditLimit)
        {
            reasons.Add($"تتجاوز الحد الائتماني: الرصيد المفتوح مع الطلبية {exposure:N0} مقابل حد {partner.CreditLimit:N0}");
        }

        if (profit.Loss)
        {
            reasons.Add($"طلبية غير مربحة للشركة: صافي الربح المتوقع {profit.NetProfit:N0} — {profit.Summary}");
        }

        return reasons;
    }
}

internal sealed class PreviewPartnerOrderHandler(
    IDistributionDbContext db, PartnerProfiles partners, ICatalogDirectory catalog, IWarehouseStock stock, IProfitPreview profit, DistributionAccess access, DistributionClock clock)
    : IQueryHandler<PreviewPartnerOrderQuery, OrderPreview>
{
    public async Task<Result<OrderPreview>> Handle(PreviewPartnerOrderQuery query, CancellationToken cancellationToken)
    {
        var partner = await partners.GetAsync(query.PartnerId, clock.Today, true, cancellationToken);
        if (partner.IsFailure)
        {
            return partner.Error;
        }

        var p = partner.Value;
        var priced = await OrderPricing.PriceAsync(catalog, query.Lines, clock.Today, cancellationToken);
        if (priced.IsFailure)
        {
            return priced.Error;
        }

        var warehouse = await stock.GetBranchWarehouseAsync(p.BranchId, cancellationToken);
        var open = await db.Orders.Where(o => o.PartnerId == p.Id && o.Status == PartnerOrderStatus.Posted).SumAsync(o => (decimal?)o.Balance, cancellationToken) ?? 0;
        var draft = PartnerOrder.Create(p, warehouse?.Id ?? Guid.Empty, priced.Value, open, clock.Today, access.Me, null);
        if (draft.IsFailure)
        {
            return draft.Error;
        }

        var preview = await OrderPreviewing.PreviewAsync(profit, draft.Value, p, cancellationToken);
        var reasons = OrderPreviewing.Reasons(p, draft.Value.ExposureAtCreation, preview);
        return new OrderPreview(preview, draft.Value.Total, open, draft.Value.ExposureAtCreation, p.CreditLimit, p.CreditHold, reasons.Count > 0, reasons);
    }
}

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
    IApprovalService approvals, IProfitPreview profit, DistributionAccess access, DistributionClock clock) : ICommandHandler<CreatePartnerOrderCommand, OrderResult>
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

            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(order);
        }, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error;
        }

        var o = result.Value;
        if (o.Status == PartnerOrderStatus.PendingApproval)
        {
            var overLimit = !p.CreditHold && p.CreditLimit > 0 && o.ExposureAtCreation > p.CreditLimit;
            await approvals.SubmitAsync(new ApprovalSubmission(
                ApprovalTypes.PartnerOrder, o.Id, $"طلبية {o.PartnerName}{(preview.Loss ? " (خاسرة)" : string.Empty)}", null,
                string.Join(" · ", OrderPreviewing.Reasons(p, o.ExposureAtCreation, preview)),
                p.CreditHold ? o.Total : overLimit ? o.ExposureAtCreation - p.CreditLimit : -preview.NetProfit,
                o.Total, o.CompanyId, o.BranchId, null, me.Id, me.Name), cancellationToken);
        }

        return new OrderResult(o.Id, o.Number, o.Status.ToString(), o.Total, o.ExposureAtCreation, p.CreditLimit);
    }
}

/// <summary>تسعير بقائمة الأسعار الافتراضية السارية؛ التكلفة المعيارية للصنف تُثبَّت على السطر (BR-15).</summary>
internal static class OrderPricing
{
    public static async Task<Result<IReadOnlyList<PricedOrderLine>>> PriceAsync(
        ICatalogDirectory catalog, IReadOnlyList<OrderLineRequest> lines, DateOnly date, CancellationToken cancellationToken)
    {
        var input = lines.Where(l => l.Quantity > 0).ToList();
        if (input.Count == 0)
        {
            return DistributionErrors.EmptyLines;
        }

        if (input.Select(l => l.ProductId).Distinct().Count() != input.Count)
        {
            return DistributionErrors.DuplicateLines;
        }

        var (_, prices) = await catalog.GetPricesAsync(null, input.Select(l => l.ProductId).ToList(), date, cancellationToken);
        if (prices.Count != input.Count)
        {
            return DistributionErrors.UnknownProducts;
        }

        return input.Select(l =>
        {
            var p = prices.First(x => x.ProductId == l.ProductId);
            return new PricedOrderLine(p.ProductId, p.Code, p.Name, p.Category, p.Unit, l.Quantity, p.Price, p.TaxRate, p.StandardCost);
        }).ToList();
    }
}

/// <summary>الترحيل: رقم رسمي + صرف من المستودع داخل المعاملة نفسها، ثم رفع حدث الربحية.</summary>
internal static class OrderPosting
{
    public static async Task<Result> PostAsync(
        PartnerOrder order, DbTransaction transaction, IDistributionUnitOfWork uow, IWarehouseStock stock, Actor by, DistributionClock clock,
        string? decidedBy, string? note, CancellationToken cancellationToken)
    {
        var number = await uow.NextNumberAsync("PO", order.BranchId, cancellationToken);
        var issued = await stock.PostAsync(
            new WarehouseStockPosting(order.WarehouseId, true, "PartnerOrder", order.Id, number,
                order.Lines.Select(l => new WarehouseStockLine(l.ProductId, l.ProductCode, l.ProductName, l.Quantity, l.UnitCost)).ToList(), by.Id, by.Name),
            transaction, cancellationToken);
        if (issued.IsFailure)
        {
            return issued;
        }

        order.Post(number, clock.UtcNow, decidedBy, note);
        return Result.Success();
    }
}

/// <summary>أثر قرار اعتماد طلبية تجاوزت الحد الائتماني: الاعتماد يرحّلها ويصرفها، والرفض يلغيها بلا أثر.</summary>
public sealed class PartnerOrderApprovalEffect(IDistributionDbContext db, IDistributionUnitOfWork uow, IWarehouseStock stock, DistributionClock clock) : IApprovalEffect
{
    public string Type => ApprovalTypes.PartnerOrder;

    public async Task<Result> ApplyAsync(ApprovalOutcome outcome, CancellationToken cancellationToken)
    {
        var approver = new Actor(outcome.DecidedById, outcome.DecidedByName);
        if (outcome.Decision != ApprovalDecision.Approve)
        {
            var pending = await db.Orders.IgnoreQueryFilters([QueryFilters.DataScope]).FirstOrDefaultAsync(o => o.Id == outcome.SourceId, cancellationToken);
            if (pending is null)
            {
                return Result.Failure(DistributionErrors.OrderNotFound);
            }

            var rejected = pending.Reject(approver.Name, outcome.Note);
            if (rejected.IsSuccess)
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            return rejected;
        }

        var posted = await uow.InTransactionAsync(async transaction =>
        {
            var order = await db.Orders.IgnoreQueryFilters([QueryFilters.DataScope]).Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == outcome.SourceId, cancellationToken);
            if (order is null || order.Status != PartnerOrderStatus.PendingApproval)
            {
                return DistributionErrors.OrderNotPending;
            }

            var result = await OrderPosting.PostAsync(order, transaction, uow, stock, approver, clock, approver.Name, outcome.Note, cancellationToken);
            if (result.IsFailure)
            {
                return result.Error;
            }

            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(true);
        }, cancellationToken);
        return posted.IsSuccess ? Result.Success() : Result.Failure(posted.Error);
    }
}

public sealed record CancelPartnerOrderCommand(Guid Id) : ICommand;

internal sealed class CancelPartnerOrderHandler(IDistributionDbContext db, IApprovalService approvals) : ICommandHandler<CancelPartnerOrderCommand>
{
    public async Task<Result> Handle(CancelPartnerOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == command.Id, cancellationToken);
        if (order is null)
        {
            return Result.Failure(DistributionErrors.OrderNotFound);
        }

        var cancelled = order.Cancel();
        if (cancelled.IsFailure)
        {
            return cancelled;
        }

        await db.SaveChangesAsync(cancellationToken);
        await approvals.CancelAsync(ApprovalTypes.PartnerOrder, order.Id, cancellationToken);
        return Result.Success();
    }
}

// ---------------------------------------------------------------------------

public sealed record AllocationRequest(Guid OrderId, decimal Amount);

public sealed record CreatePartnerReceiptCommand(Guid PartnerId, decimal Amount, string Method, string? Reference, IReadOnlyList<AllocationRequest>? Allocations) : ICommand<Guid>;

internal sealed class CreatePartnerReceiptValidator : AbstractValidator<CreatePartnerReceiptCommand>
{
    public CreatePartnerReceiptValidator()
    {
        RuleFor(c => c.Amount).GreaterThan(0);
        RuleFor(c => c.Method).Must(m => m is "Cash" or "Cheque" or "BankTransfer").WithMessage("طريقة الدفع غير معروفة.");
        RuleFor(c => c.Reference).MaximumLength(60);
    }
}

/// <summary>تحصيل من شريك: يوزَّع على طلبياته (يدوياً أو الأقدم استحقاقاً أولاً) بمطابقة كاملة (BR-08).</summary>
internal sealed class CreatePartnerReceiptHandler(
    IDistributionDbContext db, IDistributionUnitOfWork uow, PartnerProfiles partners, DistributionAccess access, DistributionClock clock)
    : ICommandHandler<CreatePartnerReceiptCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreatePartnerReceiptCommand command, CancellationToken cancellationToken)
    {
        var partner = await partners.GetAsync(command.PartnerId, clock.Today, false, cancellationToken);
        if (partner.IsFailure)
        {
            return partner.Error;
        }

        var p = partner.Value;
        return await uow.InTransactionAsync(async _ =>
        {
            var open = await db.Orders.Where(o => o.PartnerId == p.Id && o.Status == PartnerOrderStatus.Posted && o.Balance > 0).ToListAsync(cancellationToken);
            IReadOnlyList<(PartnerOrder, decimal)> allocations = command.Allocations is { Count: > 0 } manual
                ? manual.Select(a => (open.FirstOrDefault(o => o.Id == a.OrderId)!, a.Amount)).Where(a => a.Item1 is not null).ToList()
                : PartnerReceipt.AutoAllocate(open, command.Amount);
            if (allocations.Count == 0)
            {
                return DistributionErrors.NothingToAllocate;
            }

            var number = await uow.NextNumberAsync("PRC", p.BranchId, cancellationToken);
            var created = PartnerReceipt.Create(number, p, command.Amount, command.Method, command.Reference, allocations, clock.Today, access.Me);
            if (created.IsFailure)
            {
                return created.Error;
            }

            db.Receipts.Add(created.Value);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(created.Value.Id);
        }, cancellationToken);
    }
}

// ---------------------------------------------------------------------------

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

// ---------------------------------------------------------------------------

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

public sealed record RecordCampaignCommand(Guid PartnerId, string Name, DateOnly Start, DateOnly End, decimal Cost, string? Description) : ICommand<Guid>;

internal sealed class RecordCampaignValidator : AbstractValidator<RecordCampaignCommand>
{
    public RecordCampaignValidator()
    {
        RuleFor(c => c.Name).NotEmpty().WithMessage("اسم الحملة مطلوب.").MaximumLength(150);
        RuleFor(c => c.Cost).GreaterThan(0);
        RuleFor(c => c.Description).MaximumLength(500);
    }
}

/// <summary>حملة ترويجية في منطقة الشريك: تكلفتها تُوزَّع على أيام الحملة على مركز ربحيته.</summary>
internal sealed class RecordCampaignHandler(
    IDistributionDbContext db, IDistributionUnitOfWork uow, PartnerProfiles partners, DistributionAccess access, DistributionClock clock)
    : ICommandHandler<RecordCampaignCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RecordCampaignCommand command, CancellationToken cancellationToken)
    {
        var partner = await partners.GetAsync(command.PartnerId, clock.Today, false, cancellationToken);
        if (partner.IsFailure)
        {
            return partner.Error;
        }

        return await uow.InTransactionAsync(async _ =>
        {
            var number = await uow.NextNumberAsync("PRM", partner.Value.BranchId, cancellationToken);
            var created = PromoCampaign.Create(number, partner.Value, command.Name, command.Start, command.End, command.Cost, command.Description, access.Me);
            if (created.IsFailure)
            {
                return created.Error;
            }

            db.Campaigns.Add(created.Value);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(created.Value.Id);
        }, cancellationToken);
    }
}
