namespace SmartRep.Inventory.Domain.Variances;

/// <summary>حالة بضاعة الفرق، منفصلة عن مكانها وعن المسؤولية (القرار 1).</summary>
public enum GoodsCondition
{
    /// <summary>لم يتحقق منها أحد (نقص في الصرف بادعاء المستلم).</summary>
    Unverified = 0,

    /// <summary>تالفة معزولة، خارج المتاح للبيع.</summary>
    Damaged = 1,

    /// <summary>مفقودة.</summary>
    Missing = 2,

    /// <summary>سليمة (الزيادة المعلّقة): خارج المتاح للبيع حتى التسوية المعتمدة (D5.9).</summary>
    Sound = 3,
}
