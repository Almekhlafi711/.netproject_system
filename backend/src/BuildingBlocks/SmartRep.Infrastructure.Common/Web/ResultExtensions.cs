using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Infrastructure.Common.Web;

/// <summary>
/// تحويل نتائج طبقة التطبيق (<see cref="Result"/>) إلى ردود HTTP موحدة.
/// كل فشل يُعاد بصيغة ProblemDetails القياسية (RFC 9457) مع رمز الخطأ والسبب بالعربية،
/// فتعرض الواجهة «سبب المنع» عند رفض أي عملية (NFR-14).
/// والنتائج محددة النوع (<c>Results&lt;Ok&lt;T&gt;, ProblemHttpResult&gt;</c>)، فيصف عقد الـ API رد كل نقطة تستخدمها،
/// ومنه يُولَّد عميل الواجهات بأنواعه (F0.6). من يقرأ النتيجة في مرشّح يفك غلافها أولاً (<see cref="INestedHttpResult"/>).
/// </summary>
public static class ResultExtensions
{
    public static ProblemHttpResult ToProblem(this Result result)
    {
        if (result.IsSuccess)
        {
            throw new InvalidOperationException("لا يمكن تحويل نتيجة ناجحة إلى خطأ.");
        }

        var error = result.Error;
        var extensions = new Dictionary<string, object?>
        {
            ["code"] = error.Code,
        };

        // أخطاء التحقق تُعاد كقائمة مرتبطة بأسماء الحقول ليعرضها النموذج بجانب كل حقل
        if (error is ValidationError validationError)
        {
            extensions["errors"] = validationError.Errors
                .GroupBy(e => e.Code)
                .ToDictionary(g => g.Key, g => g.Select(e => e.Message).ToArray());
        }

        return TypedResults.Problem(
            title: Title(error.Type),
            detail: error.Message,
            statusCode: StatusCode(error.Type),
            type: $"https://smartrep.local/errors/{error.Code}",
            extensions: extensions);
    }

    /// <summary>نجاح ← 200 مع القيمة، فشل ← ProblemDetails.</summary>
    public static Results<Ok<T>, ProblemHttpResult> ToOk<T>(this Result<T> result) =>
        result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblem();

    /// <summary>نجاح ← 204 بلا محتوى، فشل ← ProblemDetails.</summary>
    public static Results<NoContent, ProblemHttpResult> ToNoContent(this Result result) =>
        result.IsSuccess ? TypedResults.NoContent() : result.ToProblem();

    /// <summary>نجاح الإنشاء ← 201 مع رابط المورد الجديد في ترويسة Location.</summary>
    public static Results<Created<T>, ProblemHttpResult> ToCreated<T>(this Result<T> result, Func<T, string> location) =>
        result.IsSuccess ? TypedResults.Created(location(result.Value), result.Value) : result.ToProblem();

    private static int StatusCode(ErrorType type) => type switch
    {
        ErrorType.Validation => StatusCodes.Status400BadRequest,
        ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorType.Forbidden => StatusCodes.Status403Forbidden,
        ErrorType.NotFound => StatusCodes.Status404NotFound,
        ErrorType.Conflict => StatusCodes.Status409Conflict,
        ErrorType.BusinessRule => StatusCodes.Status422UnprocessableEntity,
        _ => StatusCodes.Status500InternalServerError,
    };

    private static string Title(ErrorType type) => type switch
    {
        ErrorType.Validation => "بيانات غير صالحة",
        ErrorType.Unauthorized => "يلزم تسجيل الدخول",
        ErrorType.Forbidden => "لا تملك الصلاحية",
        ErrorType.NotFound => "غير موجود",
        ErrorType.Conflict => "تعارض",
        ErrorType.BusinessRule => "العملية مرفوضة وفق قواعد العمل",
        _ => "خطأ في الخادم",
    };
}
