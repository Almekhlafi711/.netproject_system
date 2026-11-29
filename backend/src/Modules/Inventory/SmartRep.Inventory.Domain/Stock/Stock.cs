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
/// حركة مخزون: سجل إضافة فقط، لا يُعدَّل ولا يُحذف. الرصيد ناتج الحركات (BR-09)،
/// وكل تصحيح يكون حركة جديدة (تسوية) لا تعديلاً لحركة سابقة.
/// </summary>
public sealed class StockMovement : Entity
{
    private StockMovement(Guid id)
        : base(id)
    {
    }

    private StockMovement()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid LocationId { get; private set; }

    /// <summary>مندوب السيارة وفريقها (منسوخان من الموقع لمرشح النطاق).</summary>
    public Guid? RepId { get; private set; }

    public Guid? TeamId { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductCode { get; private set; } = null!;

    public string ProductName { get; private set; } = null!;

    /// <summary>موجبة للداخل وسالبة للخارج.</summary>
    public decimal Quantity { get; private set; }

    public decimal UnitCost { get; private set; }

    public MovementType Type { get; private set; }

    /// <summary>نوع المستند الذي أحدث الحركة (تحويل، فاتورة، مرتجع، جرد...).</summary>
    public string DocumentKind { get; private set; } = null!;

    /// <summary>المستند الذي أحدث الحركة.</summary>
    public Guid DocumentId { get; private set; }

    /// <summary>رقم المستند (نسخة للعرض).</summary>
    public string DocumentNumber { get; private set; } = null!;

    /// <summary>وقت الحركة (UTC).</summary>
    public DateTime OccurredAtUtc { get; private set; }

    /// <summary>المستخدم الذي أحدث الحركة.</summary>
    public Guid? ByUserId { get; private set; }

    /// <summary>اسم من أحدث الحركة.</summary>
    public string ByName { get; private set; } = null!;

    /// <summary>الرصيد بعد الحركة: يجعل كشف الحركة مقروءاً كدفتر أستاذ دون إعادة حساب.</summary>
    public decimal BalanceAfter { get; private set; }

    internal static StockMovement Create(StockLocation location, ProductRef product, decimal quantity, MovementType type, DocumentRef doc, DateTime nowUtc, Guid? byId, string byName, decimal balanceAfter) =>
        new(SequentialGuid.New())
        {
            CompanyId = location.CompanyId,
            BranchId = location.BranchId,
            LocationId = location.Id,
            RepId = location.RepId,
            TeamId = location.TeamId,
            ProductId = product.Id,
            ProductCode = product.Code,
            ProductName = product.Name,
            Quantity = quantity,
            UnitCost = product.UnitCost,
            Type = type,
            DocumentKind = doc.Kind,
            DocumentId = doc.Id,
            DocumentNumber = doc.Number,
            OccurredAtUtc = nowUtc,
            ByUserId = byId,
            ByName = byName,
            BalanceAfter = balanceAfter,
        };
}

/// <summary>
/// رصيد صنف في موقع: إسقاط (Projection) يُحدَّث في معاملة الحركة نفسها، ويشير لآخر حركة أثرت فيه.
/// لا يُعدَّل مباشرة أبداً، بل عبر <see cref="StockLedger"/> فقط.
/// </summary>
public sealed class StockBalance : AggregateRoot
{
    private StockBalance(Guid id)
        : base(id)
    {
    }

    private StockBalance()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid LocationId { get; private set; }

    public Guid? RepId { get; private set; }

    public Guid? TeamId { get; private set; }

    public Guid ProductId { get; private set; }

    public decimal Quantity { get; private set; }

    /// <summary>آخر حركة غيّرت الرصيد.</summary>
    public Guid? LastMovementId { get; private set; }

    /// <summary>وقت آخر تحديث للرصيد (UTC).</summary>
    public DateTime UpdatedAtUtc { get; private set; }

    public static StockBalance Empty(StockLocation location, Guid productId) => new(SequentialGuid.New())
    {
        CompanyId = location.CompanyId, BranchId = location.BranchId, LocationId = location.Id, RepId = location.RepId, TeamId = location.TeamId, ProductId = productId,
    };

    internal void Apply(StockMovement movement)
    {
        Quantity += movement.Quantity;
        LastMovementId = movement.Id;
        UpdatedAtUtc = movement.OccurredAtUtc;
    }
}

/// <summary>
/// دفتر المخزون: الطريق الوحيد لتغيير الأرصدة. يُنشئ الحركة ويحدّث الرصيد معاً، ويمنع السالب في الخروج.
/// </summary>
public static class StockLedger
{
    public static Result<StockMovement> Post(
        StockLocation location, StockBalance balance, ProductRef product, decimal quantity, MovementType type,
        DocumentRef doc, DateTime nowUtc, Guid? byId, string byName, bool allowNegative = false)
    {
        if (quantity < 0 && !allowNegative && balance.Quantity + quantity < 0)
        {
            return InventoryErrors.InsufficientStock(product.Name, balance.Quantity, -quantity);
        }

        var movement = StockMovement.Create(location, product, quantity, type, doc, nowUtc, byId, byName, balance.Quantity + quantity);
        balance.Apply(movement);
        return movement;
    }
}
