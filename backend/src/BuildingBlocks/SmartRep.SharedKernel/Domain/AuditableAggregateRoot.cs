namespace SmartRep.SharedKernel.Domain;

/// <summary>
/// جذر تجميع مع حقول التدقيق والحذف المنطقي جاهزة. أغلب البيانات المرجعية
/// (الفروع، العملاء، الأصناف...) ترث منه.
/// </summary>
public abstract class AuditableAggregateRoot : AggregateRoot, IAuditable, ISoftDeletable
{
    protected AuditableAggregateRoot(Guid id)
        : base(id)
    {
    }

    protected AuditableAggregateRoot()
    {
    }

    public DateTime CreatedAtUtc { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTime? ModifiedAtUtc { get; set; }

    public Guid? ModifiedBy { get; set; }

    public bool IsDeleted { get; set; }

    public DateTime? DeletedAtUtc { get; set; }

    public Guid? DeletedBy { get; set; }
}
