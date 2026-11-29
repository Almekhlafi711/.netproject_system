namespace SmartRep.SharedKernel.Domain;

/// <summary>
/// الأساس لكل كيان له هوية. المساواة بين كيانين تكون بالمعرّف لا بالقيم،
/// فعميلان بنفس الاسم يبقيان عميلين مختلفين.
/// </summary>
public abstract class Entity : IEquatable<Entity>
{
    private readonly List<IDomainEvent> _domainEvents = [];

    protected Entity(Guid id) => Id = id;

    /// <summary>مطلوب لـ EF Core فقط عند تحميل الكيان من القاعدة.</summary>
    protected Entity()
    {
    }

    public Guid Id { get; protected init; }

    /// <summary>الأحداث التي وقعت ولم تُنشر بعد. يقرؤها Interceptor الـ Outbox عند الحفظ.</summary>
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);

    public bool Equals(Entity? other) =>
        other is not null && other.GetType() == GetType() && other.Id == Id;

    public override bool Equals(object? obj) => obj is Entity entity && Equals(entity);

    public override int GetHashCode() => HashCode.Combine(GetType(), Id);

    public static bool operator ==(Entity? left, Entity? right) => Equals(left, right);

    public static bool operator !=(Entity? left, Entity? right) => !Equals(left, right);
}
