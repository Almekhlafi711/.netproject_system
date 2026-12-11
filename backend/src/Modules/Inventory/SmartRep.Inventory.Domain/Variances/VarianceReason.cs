namespace SmartRep.Inventory.Domain.Variances;

/// <summary>
/// سبب فرق سطر الاستلام كما ادّعاه المستلم (D5.4، D5.7): ادعاء لا حكم، يحدد من تُسمع إفادته ومن يُنسب إليه الفرق قبل القرار.
/// </summary>
public enum VarianceReason
{
    /// <summary>نقص في الصرف: المرسل لم يصرف الكمية كاملة. المنسوب إليه المرسل.</summary>
    ShortDispatched = 0,

    /// <summary>تالف: وصلت البضاعة تالفة، فهي في الوجهة معزولة لا تُباع، في عهدة المستلم.</summary>
    Damaged = 1,

    /// <summary>مفقود: لم تصل، ومكانها غير معروف.</summary>
    Lost = 2,

    /// <summary>زيادة في الصرف: عدّ المستلم أكثر من المصروف (D5.9). يُعيَّن آلياً لكل زيادة.</summary>
    OverDispatched = 3,
}
