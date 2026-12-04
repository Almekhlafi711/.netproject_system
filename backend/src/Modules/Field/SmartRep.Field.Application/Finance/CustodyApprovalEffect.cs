using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Domain;
using SmartRep.Field.Domain.Finance;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Application.Finance;

/// <summary>أثر قرار العهدة: تُعتمد فتنتظر التسليم، أو تُرفض. يُنفَّذ بعد حفظ القرار وآمن للتكرار (F2.2).</summary>
public sealed class CustodyApprovalEffect(IFieldDbContext db, TimeProvider time) : IApprovalEffect
{
    public string Type => ApprovalTypes.Custody;

    public async Task<Result> ApplyAsync(ApprovalOutcome outcome, CancellationToken cancellationToken)
    {
        var custody = await db.Custodies.IgnoreQueryFilters([QueryFilters.DataScope]).FirstOrDefaultAsync(c => c.Id == outcome.SourceId, cancellationToken);
        if (custody is null)
        {
            return Result.Failure(FieldErrors.CustodyNotFound);
        }

        if (custody.Status != CustodyStatus.PendingApproval)
        {
            return Result.Success(); // حدث مُعاد (F2.2): خرج المستند من «بانتظار الاعتماد» بهذا القرار من قبل، فلا يُطبَّق مرتين (وقد تكون سُلِّمت بعده)
        }

        var decided = custody.Decide(outcome.Decision == ApprovalDecision.Approve, outcome.DecidedByName, outcome.Note, time.GetUtcNow().UtcDateTime);
        if (decided.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return decided;
    }
}
