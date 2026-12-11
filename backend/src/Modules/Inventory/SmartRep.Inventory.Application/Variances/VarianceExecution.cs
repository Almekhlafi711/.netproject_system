using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Domain;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Variances;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application.Variances;

/// <summary>
/// تنفيذ قرار فرق الاستلام (F5.5): الاعتماد يرحّل الحركات ويغلق التحويل في معاملة واحدة، وإن تعذّر حُفظ سببه على الحالة
/// وحدها دون أي حركة جزئية. الرفض أو الإعادة يرسل التحويل لإعادة العدّ.
/// </summary>
public sealed class VarianceExecution(IInventoryDbContext db, IStockWrites writes, VarianceSettlement settlement)
{
    public async Task<Result> ApproveAsync(Guid varianceId, Actor by, string? note, DateTime nowUtc, bool retry, CancellationToken cancellationToken)
    {
        var settled = await writes.RunAsync(
            async () =>
            {
                var (variance, transfer) = await LoadAsync(varianceId, cancellationToken);
                if (variance is null || transfer is null)
                {
                    return Result.Failure(InventoryErrors.VarianceNotFound);
                }

                // حدث مُعاد أو إعادة تنفيذ لحالة نُفّذت: لا يُرحَّل شيء مرتين. والحدث المُعاد على حالة تعذّر تنفيذها يبقى
                // تعذّراً (لا يُبلَّغ المحرك «منفّذ» وما رُحّل شيء)
                var expected = retry ? VarianceStatus.SettlementFailed : VarianceStatus.AwaitingApproval;
                if (variance.Status != expected)
                {
                    return variance.Status switch
                    {
                        VarianceStatus.Settled when !retry => Result.Success(),
                        VarianceStatus.SettlementFailed => Result.Failure(InventoryErrors.VarianceSettlementFailed(variance.FailureReason)),
                        _ => Result.Failure(InventoryErrors.InvalidStatus),
                    };
                }

                var posted = await settlement.PostAsync(variance, by, nowUtc, cancellationToken);
                if (posted.IsFailure)
                {
                    return posted;
                }

                variance.MarkSettled(by.Name, note, nowUtc);
                transfer.Settle(by.Name, nowUtc);
                await db.SaveChangesAsync(cancellationToken);
                return Result.Success();
            },
            cancellationToken);

        if (settled.IsSuccess || settled.Error == InventoryErrors.VarianceNotFound || settled.Error == InventoryErrors.InvalidStatus
            || settled.Error.Code == InventoryErrors.VarianceSettlementFailed(null).Code)
        {
            return settled;
        }

        // تعذّر التنفيذ: أُلغيت المعاملة كلها، ويُحفظ السبب على الحالة وحدها لتبقى مفتوحة بمتابعة المعتمد
        var (failed, _) = await LoadAsync(varianceId, cancellationToken);
        if (failed is not null && failed.MarkSettlementFailed(by.Name, note, settled.Error.Message, nowUtc).IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return settled;
    }

    public async Task<Result> SendToRecountAsync(Guid varianceId, string decidedBy, string? note, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var (variance, transfer) = await LoadAsync(varianceId, cancellationToken);
        if (variance is null || transfer is null)
        {
            return Result.Failure(InventoryErrors.VarianceNotFound);
        }

        if (variance.Status != VarianceStatus.AwaitingApproval)
        {
            return Result.Success(); // حدث مُعاد
        }

        variance.SendToRecount(decidedBy, note, nowUtc);
        transfer.SendBackForRecount();
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private async Task<(TransferVariance? Variance, StockTransfer? Transfer)> LoadAsync(Guid varianceId, CancellationToken cancellationToken)
    {
        var variance = await db.Variances.IgnoreQueryFilters([QueryFilters.DataScope]).Include(v => v.Lines)
            .FirstOrDefaultAsync(v => v.Id == varianceId, cancellationToken);
        var transfer = variance is null
            ? null
            : await db.Transfers.IgnoreQueryFilters([QueryFilters.DataScope]).Include(t => t.Lines).FirstOrDefaultAsync(t => t.Id == variance.TransferId, cancellationToken);
        return (variance, transfer);
    }
}
