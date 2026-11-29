using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Organization.Domain.Companies;

/// <summary>
/// الشركة: قمة الهيكل التنظيمي (شركة ← فرع ← منطقة ← فريق ← مندوب، القسم 3.9.1).
/// النظام يُنصَّب عادةً لشركة واحدة، لكن التصميم يسمح بأكثر من شركة دون تعديل.
/// </summary>
public sealed class Company : AuditableAggregateRoot
{
    private Company(Guid id, string code, string name, string? taxNumber)
        : base(id)
    {
        Code = code;
        Name = name;
        TaxNumber = taxNumber;
        IsActive = true;
    }

    private Company()
    {
    }

    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    /// <summary>الرقم الضريبي، يظهر في الفواتير الرسمية.</summary>
    public string? TaxNumber { get; private set; }

    public bool IsActive { get; private set; }

    public static Company Create(string code, string name, string? taxNumber) =>
        new(SequentialGuid.New(), CodeFormat.Normalize(code), name.Trim(), taxNumber?.Trim());

    public void Update(string name, string? taxNumber)
    {
        Name = name.Trim();
        TaxNumber = taxNumber?.Trim();
    }
}
