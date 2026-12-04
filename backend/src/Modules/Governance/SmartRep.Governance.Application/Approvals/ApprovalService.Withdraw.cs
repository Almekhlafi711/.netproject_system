using Microsoft.EntityFrameworkCore;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Governance.Application.Approvals;

public sealed partial class ApprovalService
{
    /// <summary>
    /// يلغي الطلب المفتوح لمستند ألغاه منشئه (F2.2b). إن لم يُفتح طلبه بعد (تعذّر فتحه ويُعاد) يُرمى استثناء فيُعاد السحب بعد
    /// فتحه، فلا يبقى طلب معلّق لمستند ملغى. وإن حُسم الطلب قبل السحب فلا شيء يُلغى.
    /// </summary>
    internal async Task WithdrawAsync(ApprovalWithdrawnEvent e, CancellationToken cancellationToken)
    {
        var requests = await db.ApprovalRequests.Where(r => r.Type == e.Type && r.SourceId == e.SourceId).ToListAsync(cancellationToken);
        if (requests.Count == 0)
        {
            throw new InvalidOperationException($"لم يُفتح بعد طلب اعتماد المستند {e.SourceId} ({e.Type})، فيُعاد سحبه بعد فتحه.");
        }

        var now = time.GetUtcNow().UtcDateTime;
        foreach (var r in requests.Where(r => r.Status == ApprovalStatus.Pending))
        {
            r.Cancel(e.WithdrawnById, e.WithdrawnByName, now);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
