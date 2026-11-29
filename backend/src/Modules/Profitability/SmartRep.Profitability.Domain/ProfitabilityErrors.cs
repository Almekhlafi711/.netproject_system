using SmartRep.SharedKernel.Results;

namespace SmartRep.Profitability.Domain;

/// <summary>أخطاء وحدة الربحية (FR-23..FR-30).</summary>
public static class ProfitabilityErrors
{
    public static readonly Error UnknownParameter = Error.Validation("Profit.UnknownParameter", "معامل التكلفة غير معروف.");

    public static readonly Error InvalidValue = Error.Validation("Profit.InvalidValue", "قيمة المعامل غير صالحة.");

    public static readonly Error PastEffectiveDate = Error.BusinessRule(
        "BR-14.PastEffectiveDate", "يسري المعامل الجديد من اليوم أو بعده؛ العمليات السابقة لا يُعاد احتسابها بمعاملات لاحقة.");

    public static Error VersionExists(DateOnly from) => Error.Conflict(
        "BR-14.VersionExists", $"توجد نسخة تسري من {from:yyyy-MM-dd}؛ النسخة الجديدة تبدأ بعدها (لا تُعدَّل نسخة قائمة حفاظاً على أثر القيود المحتسبة بها).");

    public static readonly Error OperationNotFound = Error.NotFound("Profit.OperationNotFound", "لا توجد قيود ربحية لهذه العملية بعد (تُحتسب خلال ثوانٍ من ترحيلها).");

    public static readonly Error AlertNotFound = Error.NotFound("Profit.AlertNotFound", "الإنذار غير موجود.");

    public static readonly Error RecommendationNotFound = Error.NotFound("Profit.RecommendationNotFound", "التوصية غير موجودة أو خارج نطاقك.");

    public static readonly Error RecommendationNotProposed = Error.Conflict(
        "FR-31.NotProposed", "التوصية ليست بانتظار المراجعة (رُفعت للاعتماد أو حُسمت).");

    public static readonly Error DismissReasonRequired = Error.Validation("FR-31.DismissReason", "سبب رفض التوصية مطلوب ويُسجَّل.");

    public static readonly Error ForecastRunning = Error.Conflict("UC-34.Running", "تحليل التنبؤ قيد التشغيل؛ أعد المحاولة بعد لحظات.");
}
