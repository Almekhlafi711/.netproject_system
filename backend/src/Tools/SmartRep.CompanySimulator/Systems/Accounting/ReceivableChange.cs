namespace SmartRep.CompanySimulator.Systems.Accounting;

/// <summary>
/// تعديل يجريه «محاسب الشركة» على ذمة عميل: رصيد جديد، أو تعطيل الاستعلام اللحظي عنه (<paramref name="Unavailable"/>) لمحاكاة
/// تعطّل الخادم لطلباته فقط دون أن يمس غيره.
/// </summary>
public sealed record ReceivableChange(decimal? Balance, bool? Unavailable);
