using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Application.Shared;
using SmartRep.Inventory.Domain;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

/// <summary>
/// أثر قرار فرق الاستلام (F5.5، UC-16): الاعتماد يرحّل الفرق على «فروق التحويل» باسم المسؤول، والرفض أو الإعادة يعيده
/// للمستلم ليعدّ من جديد. يُنفَّذ بعد حفظ القرار وآمن للتكرار (F2.2).
/// </summary>
public sealed class TransferVarianceApprovalEffect(IInventoryDbContext db, StockPoster poster, TimeProvider time) : IApprovalEffect
{
    public string Type => ApprovalTypes.TransferVariance;

    public async Task<Result> ApplyAsync(ApprovalOutcome outcome, CancellationToken cancellationToken)
    {
        var transfer = await db.Transfers.IgnoreQueryFilters([QueryFilters.DataScope]).Include(t => t.Lines)
            .FirstOrDefaultAsync(t => t.Id == outcome.SourceId, cancellationToken);
        if (transfer is null)
        {
            return Result.Failure(InventoryErrors.TransferNotFound);
        }

        if (transfer.Status != TransferStatus.PendingVariance)
        {
            return Result.Success(); // حدث مُعاد (F2.2): خرج الفرق من «بانتظار الاعتماد» بهذا القرار من قبل، فلا يُطبَّق مرتين
        }

        var by = new Actor(outcome.DecidedById, outcome.DecidedByName);
        var now = time.GetUtcNow().UtcDateTime;
        if (outcome.Decision != ApprovalDecision.Approve)
        {
            var sentBack = transfer.SendBackForRecount(by, outcome.Note, now);
            if (sentBack.IsSuccess)
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            return sentBack;
        }

        var settled = transfer.SettleVariance(by, now);
        if (settled.IsFailure)
        {
            return settled;
        }

        var posted = await poster.PostVarianceAsync(transfer, by, now, cancellationToken);
        if (posted.IsFailure)
        {
            return posted;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
