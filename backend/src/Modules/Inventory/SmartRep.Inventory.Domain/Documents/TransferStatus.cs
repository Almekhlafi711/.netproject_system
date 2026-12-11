using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Documents;

public enum TransferStatus
{
    /// <summary>في الطريق: خرج من المصدر ولم يؤكد استلامه بعد.</summary>
    InTransit = 0,
    /// <summary>استُلم كاملاً بلا فرق.</summary>
    Received = 1,
    /// <summary>استُلم بفرق فوق حد التسامح ينتظر قرار مركز الاعتمادات.</summary>
    PendingVariance = 2,
    /// <summary>استُلم بفرق سُوّي (آلياً ضمن حد التسامح أو باعتماد) على «فروق التحويل» باسم المسؤول.</summary>
    Settled = 3,

    /// <summary>رُفض فرق الاستلام: يعيد المستلم العدّ (F5.5).</summary>
    Recount = 4,
}
