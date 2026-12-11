using System.Globalization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Application.Shared;
using SmartRep.Inventory.Domain;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

/// <summary>تأكيد الاستلام أو إعادة العدّ: الكمية المستلمة لكل صنف، وسبب أي فرق (F5.5).</summary>
public sealed record ReceiveTransferCommand(Guid Id, IReadOnlyList<QtyLine>? Lines, VarianceReason? VarianceReason, string? Note) : ICommand<TransferStatus>;

internal sealed class ReceiveTransferValidator : AbstractValidator<ReceiveTransferCommand>
{
    public ReceiveTransferValidator()
    {
        RuleFor(c => c.VarianceReason).IsInEnum();
        RuleFor(c => c.Note).MaximumLength(500);
    }
}

/// <summary>
/// تأكيد الاستلام في الوجهة (UC-16، F5.5): يدخل المستلم فعلاً. والفرق بسببه الإلزامي: ما كان ضمن حد التسامح يُسوّى فوراً
/// بحركة على «فروق التحويل» باسم المسؤول، وما تجاوزه يُرفع لمحرك الاعتماد في معاملة الاستلام نفسها (F2.2b).
/// </summary>
internal sealed class ReceiveTransferHandler(IInventoryDbContext db, InventoryAccess access, StockPoster poster, IPolicyProvider policies, TimeProvider time)
    : ICommandHandler<ReceiveTransferCommand, TransferStatus>
{
    public async Task<Result<TransferStatus>> Handle(ReceiveTransferCommand command, CancellationToken cancellationToken)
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
        var tolerance = await policies.GetDecimalAsync(PolicyKeys.InventoryReceiptTolerancePercent, 0, cancellationToken);
        var received = command.Lines?.ToDictionary(l => l.ProductId, l => l.Quantity) ?? [];
        var result = transfer.Receive(received, access.Me, now, command.VarianceReason, command.Note, tolerance);
        if (result.IsFailure)
        {
            return result.Error;
        }

        var doc = new DocumentRef(transfer.Kind.ToString(), transfer.Id, transfer.Number);
        foreach (var (product, qty) in result.Value)
        {
            var posted = await poster.PostAsync(to, product, qty, MovementType.TransferIn, doc, access.Me, now, cancellationToken);
            if (posted.IsFailure)
            {
                return posted.Error;
            }
        }

        if (transfer.Status == TransferStatus.Settled)
        {
            var settled = await poster.PostVarianceAsync(transfer, access.Me, now, cancellationToken);
            if (settled.IsFailure)
            {
                return settled.Error;
            }
        }
        else if (transfer.Status == TransferStatus.PendingVariance)
        {
            transfer.RequestApproval(Request(transfer, tolerance));
        }

        await db.SaveChangesAsync(cancellationToken);
        return transfer.Status;
    }

    /// <summary>طلب اعتماد الفرق: المبلغ قيمة الفرق بالتكلفة المعيارية (تُحدَّد به درجة الاعتماد)، والمنشئ المستلم.</summary>
    private static ApprovalRequestedEvent Request(StockTransfer transfer, decimal tolerance)
    {
        var lines = transfer.VarianceLines;
        var amount = lines.Sum(l => l.Quantity * l.Product.UnitCost);
        var value = transfer.Lines.Sum(l => l.Dispatched * l.UnitCost);
        var reason = transfer.VarianceReason == VarianceReason.ShortDispatched ? "نقص في الصرف" : "تلف أو فقد في الطريق";
        var items = string.Join("، ", lines.Select(l => string.Create(CultureInfo.InvariantCulture, $"{l.Product.Name} {l.Quantity:0.##}")));
        return new ApprovalRequestedEvent(
            ApprovalTypes.TransferVariance, transfer.Id, $"فرق استلام {transfer.Number} — {transfer.FromName} ← {transfer.ToName}", transfer.Number,
            string.Create(CultureInfo.InvariantCulture, $"{reason} (المسؤول: {transfer.ResponsibleName}): {items}. فوق حد التسامح {tolerance:0.##}%"),
            amount, value, transfer.CompanyId, transfer.BranchId, transfer.TeamId, transfer.ReceivedById!.Value, transfer.ReceivedByName!);
    }
}
