using System.Text.Json;
using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Auditing;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Application.Shared;
using SmartRep.Inventory.Application.Variances;
using SmartRep.Inventory.Domain;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.Inventory.Domain.Variances;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

/// <summary>سطر استلام: العدد المبلَّغ للصنف من بضاعة هذا التحويل، وسبب النقص إن نقص.</summary>
public sealed record ReceiveLine(Guid ProductId, decimal Quantity, VarianceReason? Reason);

public sealed record ReceiveTransferCommand(Guid Id, IReadOnlyList<ReceiveLine>? Lines, string? Note) : ICommand<TransferReceiptResult>;

/// <summary>نتيجة الاستلام: حالة التحويل، وحالة الفرق إن وُجد.</summary>
public sealed record TransferReceiptResult(TransferStatus Status, Guid? VarianceId, VarianceStatus? VarianceStatus);

internal sealed class ReceiveTransferValidator : AbstractValidator<ReceiveTransferCommand>
{
    public ReceiveTransferValidator()
    {
        RuleFor(c => c.Note).MaximumLength(500);
        RuleForEach(c => c.Lines).ChildRules(l => l.RuleFor(x => x.Quantity).GreaterThanOrEqualTo(0));
        RuleFor(c => c.Lines).Must(l => l is null || l.Select(x => x.ProductId).Distinct().Count() == l.Count)
            .WithMessage("الصنف مكرر في الاستلام.");
    }
}

/// <summary>
/// تأكيد الاستلام في الوجهة (F5.5). النطاق بضاعة هذا التحويل وحدها: الفرق = المبلَّغ − المصروف في السند، ويدخل الوجهة
/// الأقل منهما مرة واحدة (ولا يُقرأ رصيدها السابق). إن وُجد فرق تُفتح حالته ويُقيَّم المستند كاملاً: المؤهل للتسامح يُسوّى
/// في المعاملة نفسها باسم system:auto-tolerance، وغيره يُطلب فيه رد المرسل بمهلة.
/// </summary>
internal sealed class ReceiveTransferHandler(
    IInventoryDbContext db, InventoryAccess access, StockPoster poster, IStockWrites writes, TimeProvider time, TolerancePolicyReader tolerance,
    IToleranceLock toleranceLock, VarianceSettlement settlement, IPolicyProvider policies, AuditActor auditActor, VarianceNotices notices)
    : ICommandHandler<ReceiveTransferCommand, TransferReceiptResult>
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    public async Task<Result<TransferReceiptResult>> Handle(ReceiveTransferCommand command, CancellationToken cancellationToken)
    {
        TransferVariance? awaiting = null;
        var result = await writes.RunAsync(
            async () =>
            {
                auditActor.Clear();
                awaiting = null;
                var attempt = await HandleOnceAsync(command, v => awaiting = v, cancellationToken);
                auditActor.Clear();
                return attempt;
            },
            cancellationToken);

        if (result.IsSuccess && awaiting is not null)
        {
            await notices.StatementRequestedAsync(awaiting, cancellationToken);
        }

        return result;
    }

    private async Task<Result<TransferReceiptResult>> HandleOnceAsync(ReceiveTransferCommand command, Action<TransferVariance> awaitingStatement, CancellationToken cancellationToken)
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

        // جولة بعد رفض أو إعادة: الفرق متنازع عليه فلا يُسوّى آلياً
        var disputed = transfer.Status == TransferStatus.Recount;
        var lines = command.Lines ?? [];
        var now = time.GetUtcNow().UtcDateTime;
        var entered = transfer.Receive(lines.ToDictionary(l => l.ProductId, l => l.Quantity), access.Me, now, command.Note);
        if (entered.IsFailure)
        {
            return entered.Error;
        }

        var doc = new DocumentRef(transfer.Kind.ToString(), transfer.Id, transfer.Number);
        foreach (var line in transfer.Lines.Where(l => entered.Value.ContainsKey(l.ProductId)))
        {
            var posted = await poster.PostAsync(to, line.Product, entered.Value[line.ProductId], MovementType.TransferIn, doc, access.Me, now, cancellationToken);
            if (posted.IsFailure)
            {
                return posted.Error;
            }
        }

        if (transfer.Status != TransferStatus.PendingVariance)
        {
            await db.SaveChangesAsync(cancellationToken);
            return new TransferReceiptResult(transfer.Status, null, null);
        }

        var reasons = lines.Where(l => l.Reason is not null).ToDictionary(l => l.ProductId, l => l.Reason!.Value);
        var opened = TransferVariance.Open(transfer, $"{transfer.Number}-V{transfer.Round}", reasons, now, InventoryClock.BusinessDay(now));
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        var variance = opened.Value;
        db.Variances.Add(variance);

        // المستند كله أو لا شيء (القرار 4): يُقيَّم كاملاً، والسقف اليومي يُقرأ تحت قفل المستلم واليوم (القرار 3)
        var evaluation = ToleranceEvaluation.Evaluate(
            await tolerance.ReadAsync(cancellationToken),
            transfer.Lines.Select(l => new ToleranceLine(l.ProductId, l.ProductName, l.Dispatched, l.Received!.Value, reasons.GetValueOrDefault(l.ProductId), l.UnitCost)).ToList(),
            disputed);
        if (evaluation.NeedsDailyCheck)
        {
            await toleranceLock.AcquireAsync(variance.ReceiverId, variance.BusinessDay, cancellationToken);
            var used = await db.Variances.IgnoreQueryFilters([SmartRep.Application.Abstractions.Data.QueryFilters.DataScope])
                .Where(v => v.ReceiverId == variance.ReceiverId && v.BusinessDay == variance.BusinessDay && v.Status == VarianceStatus.AutoSettled)
                .SumAsync(v => (decimal?)v.DocumentValue, cancellationToken) ?? 0;
            evaluation = evaluation.WithDaily(used);
        }

        variance.RecordEvaluation(JsonSerializer.Serialize(evaluation, Json));
        if (!evaluation.Eligible)
        {
            var hours = await policies.GetIntAsync(PolicyKeys.VarianceResponseHours, 24, cancellationToken);
            variance.RequestStatement(now, now.AddHours(hours));
            await db.SaveChangesAsync(cancellationToken);
            awaitingStatement(variance);
            return new TransferReceiptResult(transfer.Status, variance.Id, variance.Status);
        }

        // الاستلام يُحفظ باسم المستلم، ثم التسوية الآلية في المعاملة نفسها باسم النظام
        await db.SaveChangesAsync(cancellationToken);
        auditActor.ActAs(AuditActor.AutoTolerance);
        var system = new Actor(Guid.Empty, AuditActor.AutoTolerance);
        var settled = await settlement.PostAsync(variance, system, now, cancellationToken);
        if (settled.IsFailure)
        {
            return settled.Error;
        }

        variance.MarkAutoSettled(now);
        transfer.Settle(AuditActor.AutoTolerance, now);
        await db.SaveChangesAsync(cancellationToken);
        return new TransferReceiptResult(transfer.Status, variance.Id, variance.Status);
    }
}
