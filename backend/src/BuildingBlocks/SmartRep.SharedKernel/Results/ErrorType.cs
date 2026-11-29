namespace SmartRep.SharedKernel.Results;

/// <summary>
/// تصنيف الخطأ. طبقة الـ API تحوّل كل تصنيف إلى رمز HTTP مناسب
/// (Validation → 400، NotFound → 404، Conflict → 409، Forbidden → 403، BusinessRule → 422).
/// </summary>
public enum ErrorType
{
    Failure = 0,
    Validation = 1,
    NotFound = 2,
    Conflict = 3,
    Forbidden = 4,
    Unauthorized = 5,

    /// <summary>مخالفة قاعدة عمل من قواعد الوثيقة (BR-xx)، مثل تجاوز الحد الائتماني.</summary>
    BusinessRule = 6,
}
