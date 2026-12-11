using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Stock;

/// <summary>
/// حركة مخزون: سجل إضافة فقط، لا يُعدَّل ولا يُحذف. الرصيد ناتج الحركات (BR-09)،
/// وكل تصحيح يكون حركة جديدة (تسوية) لا تعديلاً لحركة سابقة.
/// </summary>
[NotAudited("دفتر حركة المخزون للإضافة فقط: كل حركة تحمل مستندها ومنفّذها ووقتها")]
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

    /// <summary>المسؤول عن الكمية في حركة فرق الاستلام (المرسل أو المستلم حسب السبب، F5.5).</summary>
    public Guid? ResponsibleId { get; private set; }

    /// <summary>اسم المسؤول عن فرق الاستلام.</summary>
    public string? ResponsibleName { get; private set; }

    internal static StockMovement Create(
        StockLocation location, ProductRef product, decimal quantity, MovementType type, DocumentRef doc, DateTime nowUtc, Guid? byId, string byName,
        decimal balanceAfter, Guid? responsibleId, string? responsibleName) =>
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
            ResponsibleId = responsibleId,
            ResponsibleName = responsibleName,
        };
}
