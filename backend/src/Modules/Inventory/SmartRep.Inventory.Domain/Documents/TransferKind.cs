using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Documents;

public enum TransferKind
{
    /// <summary>تحميل سيارة مندوب من المستودع (ناتج عن طلب مخزون).</summary>
    Loading = 0,

    /// <summary>تحويل بين موقعين.</summary>
    Transfer = 1,

    /// <summary>إرجاع بضاعة من السيارة للمستودع.</summary>
    Return = 2,
}
