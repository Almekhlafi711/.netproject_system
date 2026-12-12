using System.Data.Common;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Application.Abstractions.Directory;

/// <summary>سطر حركة على مخزون سيارة المندوب: الكمية سالبة للبيع وموجبة للمرتجع.</summary>
public sealed record VanStockLine(Guid ProductId, string Code, string Name, decimal Quantity, decimal UnitCost);

/// <summary>ترحيل مستند مبيعات على سيارة المندوب (Kind: Sale أو Return).</summary>
public sealed record VanStockPosting(
    Guid RepId, VanMovementKind Kind, string DocumentKind, Guid DocumentId, string DocumentNumber, IReadOnlyList<VanStockLine> Lines, Guid ById, string ByName);

public enum VanMovementKind
{
    Sale = 0,
    Return = 1,
}

/// <summary>
/// مخزون سيارة المندوب كما تحتاجه وحدة المبيعات (BR-05: لا يُباع أكثر من رصيد السيارة). تنفّذه وحدة المخزون.
///
/// الترحيل يتم داخل معاملة المبيعات نفسها (نفس الاتصال ونفس المعاملة)، فإما أن تُحفظ الفاتورة وتُخصم الكميات معاً،
/// أو لا يحدث أي منهما. لا تبقى فاتورة بلا حركة مخزون ولا حركة بلا فاتورة، ولا يُستهلك رقم فاتورة بلا فاتورة (FR-09).
/// </summary>
public interface IVanStock
{
    /// <summary>رصيد سيارة المندوب لكل صنف (يتجاهل نطاق المستخدم: المعتمِد يرى سيارة المندوب الذي يعتمد له).</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> GetBalancesAsync(Guid repId, CancellationToken cancellationToken);

    /// <summary>
    /// الرصيد نفسه مقروءاً داخل <paramref name="transaction"/> القائمة: يستعمله فحص البيع والاعتماد تحت قفل السيارة،
    /// فيرى ما رحّلته المعاملة ولا يستعمل اتصالاً بقي مربوطاً بمعاملة محاولة سابقة أُعيدت.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, decimal>> GetBalancesAsync(Guid repId, DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>يرحّل الحركات ضمن <paramref name="transaction"/> القائمة. يفشل كاملاً إن نقص رصيد أي صنف.</summary>
    Task<Result> PostAsync(VanStockPosting posting, DbTransaction transaction, CancellationToken cancellationToken);
}
