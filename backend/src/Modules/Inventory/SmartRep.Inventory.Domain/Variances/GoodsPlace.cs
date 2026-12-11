namespace SmartRep.Inventory.Domain.Variances;

/// <summary>مكان بضاعة الفرق كما يُعرف عند الاستلام، منفصلاً عن المسؤولية (القرار 1).</summary>
public enum GoodsPlace
{
    /// <summary>غير معروف (المفقود).</summary>
    Unknown = 0,

    /// <summary>في المصدر بادعاء المستلم (نقص في الصرف)، حتى يرد المرسل.</summary>
    Source = 1,

    /// <summary>في الوجهة (التالف المعزول، والزيادة المعلّقة).</summary>
    Destination = 2,
}
