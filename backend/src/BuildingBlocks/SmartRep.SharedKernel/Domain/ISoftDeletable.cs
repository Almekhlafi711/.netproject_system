namespace SmartRep.SharedKernel.Domain;

/// <summary>
/// كيان لا يُحذف فعلياً من القاعدة، بل يُعلَّم محذوفاً ويُخفى من الاستعلامات تلقائياً.
/// السبب: الوثيقة تشترط بقاء التاريخ متاحاً للتحليل (دورة حياة العميل: «الإيقاف لا يؤدي إلى الحذف»).
/// </summary>
public interface ISoftDeletable
{
    bool IsDeleted { get; set; }

    DateTime? DeletedAtUtc { get; set; }

    Guid? DeletedBy { get; set; }
}
