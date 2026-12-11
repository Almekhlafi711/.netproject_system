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
    /// يبدأ من أدنى مستوى فيه معتمد مستقل (D5.8): يملك صلاحية النوع، في النطاق، نشط، وليس طرفاً في الواقعة.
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
            await WindowAsync(cancellationToken), s.Parties);
        await StartAtIndependentLevelAsync(request, now, cancellationToken);
        db.ApprovalRequests.Add(request);
        await db.SaveChangesAsync(cancellationToken);

        await NotifyLevelAsync(request, "طلب اعتماد جديد", NotificationLevel.Warning, cancellationToken);
    }

    /// <summary>
    /// لا معتمد مستقل في مستوى البداية: يُرفع الطلب لأدنى مستوى فيه معتمد مستقل بخطوة ظاهرة. وإن لم يوجد أحد في أي مستوى
    /// بقي في الإدارة العليا معلّقاً بخطوة تقول ذلك، ويُصعَّد بالمهلة كغيره (لا يُعتمد آلياً ولا يُلغى).
    /// </summary>
    private async Task StartAtIndependentLevelAsync(ApprovalRequest request, DateTime now, CancellationToken cancellationToken)
    {
        var company = await users.GetCompanyUsersAsync(request.CompanyId, cancellationToken);
        var from = request.CurrentLevel;
        var independent = Enumerable.Range(from, ApprovalLevels.Executive - from + 1)
            .Cast<int?>()
            .FirstOrDefault(level => company.Any(u => ApprovalAuthority.Covers(u, level!.Value, request)));
        if (independent == from)
        {
            return;
        }

        var skipped = string.Join("، ", Enumerable.Range(from, (independent ?? ApprovalLevels.Executive + 1) - from).Select(ApprovalLevels.Name));
        if (independent is { } level)
        {
            request.StartAtIndependentLevel(level, $"لا معتمد مستقل في مستوى {skipped}", now);
        }
        else
        {
            request.StartAtIndependentLevel(ApprovalLevels.Executive, $"لا معتمد مستقل في أي مستوى ({skipped}): يبقى معلّقاً حتى يتوفر معتمد مستقل", now);
        }
    }
}
