using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Stock;

public enum LocationKind
{
    Warehouse = 0,
    Van = 1,
}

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

public enum MovementType
{
    Opening = 0,
    TransferOut = 1,
    TransferIn = 2,
    Sale = 3,
    Return = 4,
    Adjustment = 5,
}

/// <summary>مرجع المستند الذي سبّب الحركة (BR-09: كل رصيد يُتتبع إلى مستنداته).</summary>
public sealed record DocumentRef(string Kind, Guid Id, string Number);

/// <summary>صنف كما يُثبَّت على الحركة (لقطة الاسم والتكلفة لحظة الحركة).</summary>
public sealed record ProductRef(Guid Id, string Code, string Name, decimal UnitCost);

/// <summary>
/// دفتر المخزون: الطريق الوحيد لتغيير الأرصدة. يُنشئ الحركة ويحدّث الرصيد معاً، ولا يقبل حركة تجعل الرصيد سالباً أياً كان
/// نوعها (والقاعدة نفسها ترفض السالب، F5.3).
/// </summary>
public static class StockLedger
{
    public static Result<StockMovement> Post(
        StockLocation location, StockBalance balance, ProductRef product, decimal quantity, MovementType type,
        DocumentRef doc, DateTime nowUtc, Guid? byId, string byName)
    {
        if (quantity < 0 && balance.Quantity + quantity < 0)
        {
            return InventoryErrors.InsufficientStock(product.Name, balance.Quantity, -quantity);
        }

        var movement = StockMovement.Create(location, product, quantity, type, doc, nowUtc, byId, byName, balance.Quantity + quantity);
        balance.Apply(movement);
        return movement;
    }
}
