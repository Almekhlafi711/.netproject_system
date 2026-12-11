using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Stock;

/// <summary>
/// موقع مخزني: مستودع فرع أو سيارة مندوب (مخزون متحرك). السيارة مربوطة بمندوبها وفريقه،
/// فيرى المندوب سيارته فقط والمشرف سيارات فريقه.
/// </summary>
public sealed class StockLocation : AuditableAggregateRoot
{
    private StockLocation(Guid id)
        : base(id)
    {
    }

    private StockLocation()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public LocationKind Kind { get; private set; }

    public Guid? RepId { get; private set; }

    public string? RepName { get; private set; }

    public Guid? TeamId { get; private set; }

    /// <summary>رقم لوحة السيارة (للسيارات فقط).</summary>
    public string? PlateNumber { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>انتقل مندوب السيارة لفريق آخر: يراها مشرفه الجديد ويعتمد تسوياتها.</summary>
    public void FollowRepTeam(Guid? teamId) => TeamId = teamId;

    public static StockLocation Warehouse(Guid companyId, Guid branchId, string code, string name) => new(SequentialGuid.New())
    {
        CompanyId = companyId, BranchId = branchId, Code = code.Trim().ToUpperInvariant(), Name = name.Trim(), Kind = LocationKind.Warehouse, IsActive = true,
    };

    public static StockLocation Van(Guid companyId, Guid branchId, string code, string name, Guid repId, string repName, Guid? teamId, string? plate) => new(SequentialGuid.New())
    {
        CompanyId = companyId, BranchId = branchId, Code = code.Trim().ToUpperInvariant(), Name = name.Trim(), Kind = LocationKind.Van,
        RepId = repId, RepName = repName, TeamId = teamId, PlateNumber = plate?.Trim(), IsActive = true,
    };

    public void SetActive(bool active) => IsActive = active;
}
