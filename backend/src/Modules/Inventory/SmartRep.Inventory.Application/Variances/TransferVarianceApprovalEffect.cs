using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application.Variances;

/// <summary>
/// أثر قرار المعتمد المستقل على فرق الاستلام (F5.5). يُنفَّذ بعد حفظ القرار وآمن للتكرار (F2.2): الحالة التي خرجت من «بانتظار
/// الاعتماد» لا تُطبَّق مرتين. التعذّر يُبلَّغ للمحرك فيُسجَّل «تعذّر التنفيذ»، والحالة تبقى مفتوحة حتى إعادة التنفيذ.
/// </summary>
public sealed class TransferVarianceApprovalEffect(VarianceExecution execution, TimeProvider time) : IApprovalEffect
{
    public string Type => ApprovalTypes.TransferVariance;

    public Task<Result> ApplyAsync(ApprovalOutcome outcome, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        return outcome.Decision == ApprovalDecision.Approve
            ? execution.ApproveAsync(outcome.SourceId, new Actor(outcome.DecidedById, outcome.DecidedByName), outcome.Note, now, retry: false, cancellationToken)
            : execution.SendToRecountAsync(outcome.SourceId, outcome.DecidedByName, outcome.Note, now, cancellationToken);
    }
}
