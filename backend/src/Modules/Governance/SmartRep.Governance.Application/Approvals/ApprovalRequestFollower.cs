using SmartRep.Application.Abstractions.Events;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Governance.Application.Approvals;

/// <summary>
/// يتبع طلبات المستندات (F2.2b، NFR-07): المستند يرفع طلب اعتماده أو سحبه في معاملته، ويلتقطه المحرك من الـ Outbox بعد الحفظ
/// فيفتح الطلب أو يلغيه. فإن تعطلت الحوكمة لحظتها يُعاد الحدث حتى ينجح، ولا يتعطل حفظ المستند نفسه.
/// </summary>
internal sealed class ApprovalRequestFollower(ApprovalService engine)
    : IDomainEventHandler<ApprovalRequestedEvent>, IDomainEventHandler<ApprovalWithdrawnEvent>, IDomainEventHandler<ApprovalExecutionRecoveredEvent>
{
    public Task Handle(ApprovalRequestedEvent domainEvent, CancellationToken cancellationToken) => engine.OpenAsync(domainEvent, cancellationToken);

    public Task Handle(ApprovalWithdrawnEvent domainEvent, CancellationToken cancellationToken) => engine.WithdrawAsync(domainEvent, cancellationToken);

    public Task Handle(ApprovalExecutionRecoveredEvent domainEvent, CancellationToken cancellationToken) => engine.RecoverExecutionAsync(domainEvent, cancellationToken);
}
