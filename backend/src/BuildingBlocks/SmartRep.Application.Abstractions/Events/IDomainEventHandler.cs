using SmartRep.SharedKernel.Domain;

namespace SmartRep.Application.Abstractions.Events;

/// <summary>
/// معالج حدث نطاق. يُستدعى من معالج الـ Outbox في الخلفية بعد نجاح حفظ العملية الأصلية،
/// فإن فشل المعالج لا تُلغى العملية الأصلية، بل يُعاد تشغيل المعالج لاحقاً.
/// لذلك يجب أن يكون كل معالج «متساوي الأثر» (Idempotent): تكرار تنفيذه لا يكرر نتيجته.
/// </summary>
public interface IDomainEventHandler<in TEvent>
    where TEvent : IDomainEvent
{
    Task Handle(TEvent domainEvent, CancellationToken cancellationToken);
}
