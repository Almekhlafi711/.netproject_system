namespace SmartRep.Inventory.Domain.Variances;

/// <summary>إفادة الطرف المسموعة إفادته (D5.7). لا تحذف الواقعة ولا تغيّر الكميات المبلَّغة.</summary>
public enum StatementStatus
{
    /// <summary>لم تُطلب (سُوّي الفرق آلياً).</summary>
    NotRequested = 0,

    /// <summary>طُلبت وتنتظر الرد.</summary>
    Requested = 1,

    /// <summary>أكد الطرف ما ادعاه المستلم.</summary>
    Confirmed = 2,

    /// <summary>اعترض الطرف.</summary>
    Contested = 3,

    /// <summary>انقضت المهلة دون رد: يُصعَّد ولا يُعد موافقة (القرار 2).</summary>
    NoResponse = 4,
}
