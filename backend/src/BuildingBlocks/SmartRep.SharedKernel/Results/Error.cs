namespace SmartRep.SharedKernel.Results;

/// <summary>
/// وصف خطأ متوقع (ليس استثناءً). نستخدمه بدل رمي Exceptions في منطق العمل،
/// لأن الرفض في هذا النظام حالة طبيعية متكررة (تجاوز ائتمان، خارج النطاق...) وليس عطلاً.
/// </summary>
/// <param name="Code">رمز ثابت يقرؤه الكود والواجهات، مثل <c>BR-06.CreditLimitExceeded</c>.</param>
/// <param name="Message">رسالة عربية مفهومة للمستخدم تشرح سبب المنع (NFR-14).</param>
/// <param name="Type">التصنيف الذي يحدد رمز HTTP.</param>
public record Error(string Code, string Message, ErrorType Type)
{
    /// <summary>يمثل «لا يوجد خطأ» في النتائج الناجحة.</summary>
    public static readonly Error None = new(string.Empty, string.Empty, ErrorType.Failure);

    public static readonly Error NullValue = new("General.Null", "القيمة المطلوبة غير موجودة.", ErrorType.Failure);

    public static Error Failure(string code, string message) => new(code, message, ErrorType.Failure);

    public static Error Validation(string code, string message) => new(code, message, ErrorType.Validation);

    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);

    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);

    public static Error Forbidden(string code, string message) => new(code, message, ErrorType.Forbidden);

    public static Error Unauthorized(string code, string message) => new(code, message, ErrorType.Unauthorized);

    /// <summary>
    /// مخالفة قاعدة عمل. يُفضَّل أن يبدأ الرمز برقم القاعدة من الوثيقة (مثل <c>BR-05</c>)
    /// حتى يمكن تتبع أي رفض في النظام إلى القاعدة التي سببته.
    /// </summary>
    public static Error BusinessRule(string code, string message) => new(code, message, ErrorType.BusinessRule);
}
