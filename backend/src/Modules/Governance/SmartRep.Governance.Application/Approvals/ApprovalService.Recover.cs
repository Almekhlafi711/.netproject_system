using Microsoft.EntityFrameworkCore;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Governance.Application.Approvals;

public sealed partial class ApprovalService
{
    /// <summary>
    /// نجحت إعادة تنفيذ أثر قرار تعذّر تنفيذه (F5.5): آخر طلب حُسم على المستند وتنفيذه «تعذّر» يصير «منفّذ». حدث مُعاد
    /// أو طلب منفّذ أصلاً لا يغيّر شيئاً.
    /// </summary>
    internal async Task RecoverExecutionAsync(ApprovalExecutionRecoveredEvent e, CancellationToken cancellationToken)
    {
        var request = await db.ApprovalRequests.Include(r => r.Steps)
            .Where(r => r.Type == e.Type && r.SourceId == e.SourceId && r.Execution == ApprovalExecution.Failed)
            .OrderByDescending(r => r.DecidedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
        if (request is not null && request.RecordRecoveredExecution(e.ExecutedByName, time.GetUtcNow().UtcDateTime))
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
