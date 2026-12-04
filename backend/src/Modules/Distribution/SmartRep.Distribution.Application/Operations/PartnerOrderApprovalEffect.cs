using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain;
using SmartRep.Distribution.Domain.Orders;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

/// <summary>
/// أثر قرار اعتماد طلبية تجاوزت الحد الائتماني: الاعتماد يرحّلها ويصرفها، والرفض يلغيها بلا أثر. يُنفَّذ بعد حفظ القرار وآمن
/// للتكرار (F2.2).
/// </summary>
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

            if (AlreadyDecided(pending))
            {
                return Result.Success();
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
            if (order is not null && AlreadyDecided(order))
            {
                return true;
            }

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

    /// <summary>حدث مُعاد (F2.2): خرج المستند من «بانتظار الاعتماد» بهذا القرار من قبل، فلا يُطبَّق مرتين (الإلغاء من الطالب ليس أثراً للقرار).</summary>
    private static bool AlreadyDecided(PartnerOrder order) => order.Status is not (PartnerOrderStatus.PendingApproval or PartnerOrderStatus.Cancelled);
}
