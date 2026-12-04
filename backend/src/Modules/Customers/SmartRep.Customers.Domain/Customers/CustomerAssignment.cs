using SmartRep.SharedKernel.Domain;

namespace SmartRep.Customers.Domain.Customers;

/// <summary>
/// فترة إسناد العميل لمندوب. سجل تاريخي: يُنشأ ثم تُغلق فترته عند التحويل، ولا يُحذف أبداً (BR-04).
/// </summary>
public sealed class CustomerAssignment : Entity
{
    internal CustomerAssignment(
        Guid id, Guid customerId, RepInfo rep, DateOnly validFrom, DebtResponsibility? debt, string? reason,
        Guid assignedById, string assignedByName, string? previousRepName, DateTime assignedAtUtc)
        : base(id)
    {
        CustomerId = customerId;
        RepId = rep.UserId;
        RepName = rep.Name;
        TeamId = rep.TeamId;
        ValidFrom = validFrom;
        DebtResponsibility = debt;
        Reason = reason;
        AssignedById = assignedById;
        AssignedByName = assignedByName;
        PreviousRepName = previousRepName;
        AssignedAtUtc = assignedAtUtc;
    }

    private CustomerAssignment()
    {
    }

    public Guid CustomerId { get; private set; }

    public Guid RepId { get; private set; }

    public string RepName { get; private set; } = null!;

    public Guid? TeamId { get; private set; }

    public DateOnly ValidFrom { get; private set; }

    /// <summary>فارغ = الإسناد الحالي.</summary>
    public DateOnly? ValidTo { get; private set; }

    /// <summary>قرار مسؤولية الدين عند التحويل (فارغ في أول إسناد).</summary>
    public DebtResponsibility? DebtResponsibility { get; private set; }

    public string? Reason { get; private set; }

    /// <summary>اسم المندوب السابق قبل هذا الإسناد (فارغ في الإسناد الأول).</summary>
    public string? PreviousRepName { get; private set; }

    /// <summary>المستخدم الذي نفّذ الإسناد.</summary>
    public Guid AssignedById { get; private set; }

    /// <summary>اسم من نفّذ الإسناد (نسخة للعرض).</summary>
    public string AssignedByName { get; private set; } = null!;

    /// <summary>وقت تنفيذ الإسناد (UTC).</summary>
    public DateTime AssignedAtUtc { get; private set; }

    internal void Close(DateOnly validTo) => ValidTo = validTo;
}
