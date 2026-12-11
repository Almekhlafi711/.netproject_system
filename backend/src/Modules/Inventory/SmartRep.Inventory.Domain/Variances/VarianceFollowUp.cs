namespace SmartRep.Inventory.Domain.Variances;

/// <summary>من عليه الإجراء التالي الآن (المتابعة، D5.7).</summary>
public enum VarianceFollowUp
{
    None = 0,

    /// <summary>المرسل: إفادته.</summary>
    Sender = 1,

    /// <summary>معتمد مستقل: القرار، أو إعادة التنفيذ بعد تعذّره.</summary>
    Approver = 2,

    /// <summary>المستلم: إعادة العدّ.</summary>
    Receiver = 3,
}
