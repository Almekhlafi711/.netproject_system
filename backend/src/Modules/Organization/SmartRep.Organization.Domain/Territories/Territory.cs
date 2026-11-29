using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Organization.Domain.Territories;

/// <summary>
/// المنطقة البيعية داخل الفرع (FR-01). تُستخدم في توزيع العملاء، وفي احتساب حصص «دعم المنطقة»
/// من التكاليف الهيكلية، وفي مفاضلة القنوات بين الموزع والمناديب لكل منطقة (FR-32).
/// </summary>
public sealed class Territory : AuditableAggregateRoot
{
    private Territory(Guid id, Guid companyId, Guid branchId, string code, string name, string? description)
        : base(id)
    {
        CompanyId = companyId;
        BranchId = branchId;
        Code = code;
        Name = name;
        Description = description;
        IsActive = true;
    }

    private Territory()
    {
    }

    /// <summary>منسوخ من الفرع عند الإنشاء ليُطبَّق مرشح نطاق الشركة مباشرة دون ربط بجدول الفروع.</summary>
    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public string? Description { get; private set; }

    public bool IsActive { get; private set; }

    public static Territory Create(Guid companyId, Guid branchId, string code, string name, string? description) =>
        new(SequentialGuid.New(), companyId, branchId, CodeFormat.Normalize(code), name.Trim(), description?.Trim());

    public void Update(string name, string? description)
    {
        Name = name.Trim();
        Description = description?.Trim();
    }

    public void Deactivate() => IsActive = false;
}
