using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Policies;

namespace SmartRep.Governance.Application.Approvals;

public sealed partial class ApprovalService
{
    /// <summary>
    /// يفتح طلب المستند من حدثه بعد حفظ المستند (F2.2b): يحدد المستوى بحسب السياسة ويبدأ فوق مستوى المنشئ، ويُشعر المعتمِدين.
    /// آمن للتكرار: الطلب يحمل معرّف الحدث، فالحدث المُعاد لا يفتح طلباً ثانياً.
    /// </summary>
    internal async Task OpenAsync(ApprovalRequestedEvent s, CancellationToken cancellationToken)
    {
        if (await db.ApprovalRequests.AnyAsync(r => r.Id == s.EventId, cancellationToken))
        {
            return;
        }

        var now = time.GetUtcNow().UtcDateTime;

        // إعادة تقديم المستند نفسه تُلغي الطلب المفتوح السابق
        var previous = await db.ApprovalRequests.Where(r => r.Type == s.Type && r.SourceId == s.SourceId && r.Status == ApprovalStatus.Pending).ToListAsync(cancellationToken);
        foreach (var p in previous)
        {
            p.Cancel(s.RequestedById, s.RequestedByName, now);
        }

        var level1 = await policies.GetDecimalAsync(PolicyKeys.ApprovalLevel1MaxAmount, 500_000, cancellationToken);
        var level2 = await policies.GetDecimalAsync(PolicyKeys.ApprovalLevel2MaxAmount, 2_000_000, cancellationToken);
        var requester = (await users.GetUsersAsync([s.RequestedById], cancellationToken)) is [var found] ? found : null;
        var requesterLevel = requester is null ? 0 : ApprovalAuthority.LevelOf(requester.Roles);

        var request = ApprovalRequest.Submit(
            s.EventId, s.Type, s.SourceId, s.Title, s.Reference, s.Reason, s.Amount, s.DocumentValue, s.CompanyId, s.BranchId, s.TeamId,
            s.RequestedById, s.RequestedByName, ApprovalLevels.ForAmount(s.Amount, level1, level2), requesterLevel + 1, now,
            await WindowAsync(cancellationToken));
        db.ApprovalRequests.Add(request);
        await db.SaveChangesAsync(cancellationToken);

        await NotifyLevelAsync(request, "طلب اعتماد جديد", NotificationLevel.Warning, cancellationToken);
    }
}
