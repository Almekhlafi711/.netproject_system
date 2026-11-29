namespace SmartRep.SharedKernel.Results;

/// <summary>
/// خطأ تحقق يجمع عدة أخطاء حقول دفعة واحدة، حتى تعرض الواجهة كل الأخطاء معاً
/// بدل أن يكتشفها المستخدم واحداً بعد الآخر.
/// </summary>
public sealed record ValidationError(IReadOnlyList<Error> Errors)
    : Error("General.Validation", "توجد أخطاء في البيانات المدخلة.", ErrorType.Validation)
{
    public static ValidationError FromResults(IEnumerable<Result> results) =>
        new(results.Where(r => r.IsFailure).Select(r => r.Error).ToList());
}
