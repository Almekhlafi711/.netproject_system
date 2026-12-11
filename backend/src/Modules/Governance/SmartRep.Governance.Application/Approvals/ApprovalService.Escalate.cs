using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Governance.Domain.Approvals;

namespace SmartRep.Governance.Application.Approvals;

public sealed partial class ApprovalService
{
    /// <summary>
    /// التصعيد الآلي (يشغّله Hangfire دورياً): كل طلب تجاوز مهلته يُرفع للمستوى الأعلى ويُشعَر معتمِدوه ومنشئه.
    /// </summary>
    public async Task<int> EscalateOverdueAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var window = await WindowAsync(cancellationToken);
        var overdue = await db.ApprovalRequests.Include(r => r.Steps).Include(r => r.Parties)
            .Where(r => r.Status == ApprovalStatus.Pending && r.DueAtUtc <= now)
            .Take(200)
            .ToListAsync(cancellationToken);
        var escalated = overdue.Where(r => r.EscalateIfOverdue(now, window)).ToList();
        if (escalated.Count == 0)
        {
            return 0;
        }

        await db.SaveChangesAsync(cancellationToken);
        foreach (var r in escalated)
        {
            await NotifyLevelAsync(r, "طلب اعتماد مُصعَّد (تجاوز المهلة)", NotificationLevel.Critical, cancellationToken);
            await notifier.NotifyAsync(
                [r.RequestedById],
                new NotificationMessage("approval.escalated", $"صُعِّد طلبك: {r.Title}", $"لم يُتخذ قرار في المهلة، فأُحيل إلى {ApprovalLevels.Name(r.CurrentLevel)}.",
                    NotificationLevel.Info, "gov.approvals"),
                cancellationToken);
        }

        return escalated.Count;
    }
}
