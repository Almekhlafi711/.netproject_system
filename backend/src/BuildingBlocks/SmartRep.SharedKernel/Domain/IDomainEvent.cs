namespace SmartRep.SharedKernel.Domain;

/// <summary>
/// حدث نطاق: شيء مهم وقع داخل الكيان (مثل «رُحّلت الفاتورة»).
/// لا يُنفَّذ أثره فوراً داخل الكيان، بل يُحفظ في الـ Outbox ويُعالَج بعد نجاح الحفظ،
/// فلا يتأخر رد المستخدم بسبب الأعمال التابعة (NFR-02).
/// </summary>
public interface IDomainEvent
{
    Guid EventId { get; }

    DateTime OccurredOnUtc { get; }
}

/// <summary>أساس مريح لأحداث النطاق يملأ المعرّف والوقت تلقائياً.</summary>
public abstract record DomainEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.CreateVersion7();

    public DateTime OccurredOnUtc { get; init; } = DateTime.UtcNow;
}
