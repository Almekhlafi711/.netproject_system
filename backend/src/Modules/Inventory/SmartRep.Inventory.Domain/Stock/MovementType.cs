using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Stock;

public enum MovementType
{
    /// <summary>رصيد افتتاحي.</summary>
    Opening = 0,
    /// <summary>خروج من المصدر بتحويل أو تحميل.</summary>
    TransferOut = 1,
    /// <summary>دخول للوجهة عند تأكيد الاستلام.</summary>
    TransferIn = 2,
    /// <summary>بيع: فاتورة من السيارة، أو طلبية شريك من المستودع.</summary>
    Sale = 3,
    /// <summary>مرتجع: يعود للسيارة أو للمستودع.</summary>
    Return = 4,
    /// <summary>تسوية جرد معتمدة.</summary>
    Adjustment = 5,

    /// <summary>فرق استلام مسوّى على موقع «فروق التحويل» باسم المسؤول (F5.5).</summary>
    Variance = 6,
}
