using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.SharedKernel.Policies;

namespace SmartRep.Governance.Application.Approvals;

/// <summary>
/// محرك الاعتماد والتصعيد (UC-21): تنفيذ <see cref="IApprovalService"/>. الطلب يُفتح ويُسحب من أحداث المستندات
/// (<see cref="ApprovalRequestFollower"/>)، والقرار النهائي يُحفظ مع حدثه في معاملة واحدة، وأثره يُنفَّذ بعده في الوحدة صاحبة
/// المستند (<see cref="ExecuteApprovalDecision"/>).
/// حالة لكل ملف: الفتح (<c>ApprovalService.Open.cs</c>)، والسحب، والقرار، والتصعيد؛ وهنا ما تشترك فيه: إشعار مستوى الطلب ومهلته.
/// </summary>
public sealed partial class ApprovalService(
    IGovernanceDbContext db,
    ICurrentUser user,
    IUserDirectory users,
    INotifier notifier,
    IPolicyProvider policies,
    TimeProvider time) : IApprovalService
{
    private async Task NotifyLevelAsync(ApprovalRequest request, string title, NotificationLevel level, CancellationToken cancellationToken)
    {
        var company = await users.GetCompanyUsersAsync(request.CompanyId, cancellationToken);
        var targets = company.Where(u => u.IsActive && u.Id != request.RequestedById && ApprovalAuthority.Covers(u, request.CurrentLevel, request)).Select(u => u.Id).ToList();
        await notifier.NotifyAsync(
            targets,
            new NotificationMessage("approval.pending", $"{title}: {request.Title}",
                $"{request.RequestedByName} · {request.Reason} · {request.Amount:N0} ر.ي", level, "gov.approvals"),
            cancellationToken);
    }

    private async Task<TimeSpan> WindowAsync(CancellationToken cancellationToken) =>
        TimeSpan.FromHours(await policies.GetIntAsync(PolicyKeys.ApprovalEscalationHours, 24, cancellationToken));
}
