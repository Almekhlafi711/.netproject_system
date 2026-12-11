namespace SmartRep.Inventory.Domain.Variances;

/// <summary>دورة حالة فرق الاستلام (F5.5).</summary>
public enum VarianceStatus
{
    /// <summary>سُوّي آلياً ضمن حد التسامح (system:auto-tolerance).</summary>
    AutoSettled = 0,

    /// <summary>بانتظار إفادة الطرف المسموعة إفادته، بمهلة.</summary>
    AwaitingStatement = 1,

    /// <summary>بانتظار قرار معتمد مستقل في محرك الاعتماد.</summary>
    AwaitingApproval = 2,

    /// <summary>اعتُمد ونُفّذت حركاته.</summary>
    Settled = 3,

    /// <summary>اعتُمد وتعذّر تنفيذه (رصيد أو تكلفة أو جرد مفتوح)؛ يبقى مفتوحاً حتى يُعاد التنفيذ.</summary>
    SettlementFailed = 4,

    /// <summary>رُفض أو أُعيد: يُعاد عدّ التحويل وتُفتح جولة جديدة.</summary>
    SentToRecount = 5,
}
