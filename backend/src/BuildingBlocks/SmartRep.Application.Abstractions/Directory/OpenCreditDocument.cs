namespace SmartRep.Application.Abstractions.Directory;

/// <summary>
/// مستند آجل ما زال عليه رصيد (فاتورة مندوب أو طلبية شريك): لتحميل تكلفة حمل الدين المتأخر يومياً على ربحيته (FR-24).
/// </summary>
public sealed record OpenCreditDocument(Guid DocumentId, DateOnly DocumentDate, DateOnly DueDate, decimal Balance);
