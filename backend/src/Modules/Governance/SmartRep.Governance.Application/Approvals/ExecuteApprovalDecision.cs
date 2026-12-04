using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Events;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Application.Approvals;

/// <summary>
/// تنفيذ أثر القرار النهائي (F2.2، الحالة 3.8.3): يلتقط حدث القرار من الـ Outbox بعد حفظه، فتطبّق الوحدة صاحبة المستند
/// أثره في معاملتها (<see cref="IApprovalEffect"/>)، ثم تُسجَّل النتيجة على الطلب: «منفّذ»، أو «تعذّر التنفيذ» بسببه
/// ويُبلَّغ المنشئ والمعتمِد.
/// <list type="bullet">
/// <item>حدث مُعاد بعد تسجيل النتيجة يُتجاهل هنا.</item>
/// <item>وإن انقطع الخادم بعد الأثر وقبل تسجيل نتيجته، فالوحدة تعرف من حالة مستندها أن الأثر طُبِّق فلا تكرره.</item>
/// <item>الاستثناء (انقطاع القاعدة مثلاً) يُرمى، فيعيد الـ Outbox المحاولة والطلب ما زال «قيد التنفيذ».</item>
/// </list>
/// </summary>
internal sealed class ExecuteApprovalDecision(IGovernanceDbContext db, IEnumerable<IApprovalEffect> effects, INotifier notifier, TimeProvider time)
    : IDomainEventHandler<ApprovalDecidedEvent>
{
    public async Task Handle(ApprovalDecidedEvent domainEvent, CancellationToken cancellationToken)
    {
        var request = await db.ApprovalRequests.Include(r => r.Steps).FirstOrDefaultAsync(r => r.Id == domainEvent.RequestId, cancellationToken);
        if (request is not { Execution: ApprovalExecution.Pending })
        {
            return;
        }

        var effect = effects.FirstOrDefault(e => e.Type == request.Type);
        var applied = effect is null
            ? Result.Success()
            : await effect.ApplyAsync(
                new ApprovalOutcome(
                    request.Id, request.Type, request.SourceId, (ApprovalDecision)domainEvent.Decision, domainEvent.DecidedById, domainEvent.DecidedByName, domainEvent.Note),
                cancellationToken);

        request.RecordExecution(applied.IsFailure ? applied.Error.Message : null, time.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(cancellationToken);

        if (applied.IsFailure)
        {
            await notifier.NotifyAsync(
                [request.RequestedById, domainEvent.DecidedById],
                new NotificationMessage(
                    "approval.failed", $"تعذّر تنفيذ: {request.Title}", $"صدر القرار ولم يُنفَّذ أثره: {request.ExecutionError}", NotificationLevel.Critical, "gov.approvals"),
                cancellationToken);
        }
    }
}
