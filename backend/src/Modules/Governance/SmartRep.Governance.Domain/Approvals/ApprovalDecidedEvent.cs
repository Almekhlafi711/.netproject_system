using SmartRep.SharedKernel.Domain;

namespace SmartRep.Governance.Domain.Approvals;

/// <summary>
/// قرار نهائي على طلب اعتماد (F2.2): يُحفظ في الـ Outbox مع القرار في معاملة واحدة، فلا قرار بلا حدث ولا حدث بلا قرار
/// (NFR-07). ومنه يُنفَّذ الأثر في الوحدة صاحبة المستند بعد الحفظ.
/// </summary>
public sealed record ApprovalDecidedEvent(
    Guid RequestId, string Type, Guid SourceId, Decision Decision, Guid DecidedById, string DecidedByName, string? Note) : DomainEvent;
