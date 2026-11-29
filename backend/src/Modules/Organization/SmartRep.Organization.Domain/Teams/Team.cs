using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Organization.Domain.Teams;

/// <summary>
/// فريق المبيعات بقيادة مشرف ميداني (FR-01: «إسناد المشرفين»). الفريق هو نطاق المشرف:
/// يرى مناديب فريقه ويتابعهم على الخريطة ويعتمد طلباتهم (الجدول 3-1).
/// </summary>
public sealed class Team : AuditableAggregateRoot
{
    private Team(Guid id, Guid companyId, Guid branchId, Guid? territoryId, string code, string name)
        : base(id)
    {
        CompanyId = companyId;
        BranchId = branchId;
        TerritoryId = territoryId;
        Code = code;
        Name = name;
        IsActive = true;
    }

    private Team()
    {
    }

    /// <summary>منسوخ من الفرع عند الإنشاء لتطبيق مرشح نطاق الشركة مباشرة.</summary>
    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    /// <summary>المنطقة التي يغطيها الفريق غالباً (اختيارية لأن بعض الفرق تغطي أكثر من منطقة).</summary>
    public Guid? TerritoryId { get; private set; }

    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    /// <summary>
    /// المشرف القائد (مرجع بالمعرّف لأن المستخدم في وحدة الهوية). لا يُكتب هنا مباشرة: هو انعكاس لتكليف المشرف
    /// في شاشة توزيع الفرق (المصدر الوحيد للعضوية في وحدة الهوية) يصل بحدث، فلا يختلف الهيكل عن نطاق التوكن.
    /// </summary>
    public Guid? SupervisorUserId { get; private set; }

    public bool IsActive { get; private set; }

    public static Team Create(Guid companyId, Guid branchId, Guid? territoryId, string code, string name) =>
        new(SequentialGuid.New(), companyId, branchId, territoryId, CodeFormat.Normalize(code), name.Trim());

    public void Update(string name, Guid? territoryId)
    {
        Name = name.Trim();
        TerritoryId = territoryId;
    }

    public void SyncSupervisor(Guid? supervisorUserId) => SupervisorUserId = supervisorUserId;

    public void Deactivate() => IsActive = false;
}
