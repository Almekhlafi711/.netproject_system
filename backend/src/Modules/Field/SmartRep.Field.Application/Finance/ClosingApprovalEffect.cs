using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Domain;
using SmartRep.Field.Domain.Finance;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Application.Finance;

/// <summary>
/// أثر قرار فرق الإغلاق اليومي: الاعتماد يقفل الرحلة، والإعادة تفتحها ليعيد المندوب العد. يُنفَّذ بعد حفظ القرار وآمن للتكرار (F2.2).
/// </summary>
public sealed class ClosingApprovalEffect(IFieldDbContext db, TimeProvider time) : IApprovalEffect
{
    public string Type => ApprovalTypes.DailyClosing;

    public async Task<Result> ApplyAsync(ApprovalOutcome outcome, CancellationToken cancellationToken)
    {
        var closing = await db.Closings.IgnoreQueryFilters([QueryFilters.DataScope]).FirstOrDefaultAsync(c => c.Id == outcome.SourceId, cancellationToken);
        if (closing is null)
        {
            return Result.Failure(FieldErrors.ClosingNotFound);
        }

        if (closing.Status != ClosingStatus.PendingApproval)
        {
            return Result.Success(); // حدث مُعاد (F2.2): خرج المستند من «بانتظار الاعتماد» بهذا القرار من قبل، فلا يُطبَّق مرتين
        }

        var approve = outcome.Decision == ApprovalDecision.Approve;
        var decided = closing.Decide(approve, outcome.DecidedByName, outcome.Note);
        if (decided.IsFailure)
        {
            return decided;
        }

        var trip = await db.Trips.IgnoreQueryFilters([QueryFilters.DataScope]).FirstAsync(t => t.Id == closing.TripId, cancellationToken);
        if (approve)
        {
            var closed = trip.Close(time.GetUtcNow().UtcDateTime, false);
            if (closed.IsFailure)
            {
                return closed;
            }

            trip.AnnounceClosed(await ClosingService.VisitFactsAsync(db, trip.Id, cancellationToken));
        }
        else
        {
            // الإعادة: تعود الرحلة مفتوحة فيعيد المندوب العد ويقدّم إغلاقاً جديداً
            trip.ReopenForCorrection();
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
