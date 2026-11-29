using SmartRep.SharedKernel.Results;

namespace SmartRep.Integration.Domain;

/// <summary>أخطاء وحدة Integration (التكامل مع ERP وواجهة API للأنظمة الخارجية) برسائلها العربية.</summary>
public static class IntegrationErrors
{
    public static readonly Error DayNotClosed = Error.BusinessRule(
        "BR-21.DayNotClosed", "يُصدَّر يوم العمل بعد انقضائه فقط؛ اليوم الجاري لم يُغلق بعد.");

    public static readonly Error BatchNotFound = Error.NotFound("Integration.BatchNotFound", "دفعة التصدير غير موجودة.");

    public static readonly Error ClientNotFound = Error.NotFound("Integration.ClientNotFound", "عميل الـ API غير موجود.");

    public static readonly Error ClientRevoked = Error.BusinessRule(
        "Integration.ClientRevoked", "هذا العميل ملغى نهائياً؛ أنشئ عميلاً جديداً إن احتجت.");

    public static readonly Error ClientNameTaken = Error.Conflict("Integration.ClientNameTaken", "يوجد عميل فعّال بهذا الاسم.");

    public static readonly Error InvalidScopes = Error.Validation(
        "Integration.InvalidScopes", "اختر نطاقاً واحداً على الأقل من النطاقات المعروفة.");
}
