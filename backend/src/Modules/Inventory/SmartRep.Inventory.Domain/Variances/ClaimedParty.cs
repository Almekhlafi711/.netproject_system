namespace SmartRep.Inventory.Domain.Variances;

/// <summary>الطرف المنسوب إليه الفرق بحسب السبب المدَّعى، قبل القرار (D5.7). النسبة ادعاء لا تحميل.</summary>
public enum ClaimedParty
{
    /// <summary>المرسل (نقص أو زيادة في الصرف).</summary>
    Sender = 0,

    /// <summary>غير محدد: خسارة طريق (تلف أو فقد).</summary>
    Undetermined = 1,
}
