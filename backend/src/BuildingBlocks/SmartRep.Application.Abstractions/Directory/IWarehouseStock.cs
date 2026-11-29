using System.Data.Common;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Application.Abstractions.Directory;

/// <summary>سطر صرف أو إرجاع على المستودع (الكمية موجبة دائماً، والاتجاه من نوع الترحيل).</summary>
public sealed record WarehouseStockLine(Guid ProductId, string Code, string Name, decimal Quantity, decimal UnitCost);

/// <summary>ترحيل مستند قناة الشركاء على المستودع: صرف طلبية (Issue) أو استلام مرتجع سليم (Receive).</summary>
public sealed record WarehouseStockPosting(
    Guid WarehouseId, bool Issue, string DocumentKind, Guid DocumentId, string DocumentNumber, IReadOnlyList<WarehouseStockLine> Lines, Guid ById, string ByName);

/// <summary>
/// مخزون المستودع كما تحتاجه وحدة التوزيع: طلبية الموزع تُصرف من مستودع الفرع، والرصيد ناتج الحركات (BR-09).
/// الترحيل ضمن معاملة المستند نفسها (نفس الاتصال)، فلا طلبية بلا صرف ولا صرف بلا طلبية. تنفّذه وحدة المخزون.
/// </summary>
public interface IWarehouseStock
{
    /// <summary>مستودع الفرع الرئيسي (الذي تُصرف منه طلبيات الشركاء).</summary>
    Task<DirectoryWarehouse?> GetBranchWarehouseAsync(Guid branchId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, decimal>> GetBalancesAsync(Guid warehouseId, CancellationToken cancellationToken);

    /// <summary>يرحّل الحركات ضمن <paramref name="transaction"/>. يفشل كاملاً إن نقص رصيد أي صنف عند الصرف.</summary>
    Task<Result> PostAsync(WarehouseStockPosting posting, DbTransaction transaction, CancellationToken cancellationToken);
}
