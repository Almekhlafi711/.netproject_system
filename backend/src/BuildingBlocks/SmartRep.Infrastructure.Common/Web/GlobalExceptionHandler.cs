using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace SmartRep.Infrastructure.Common.Web;

/// <summary>
/// آخر خط لمعالجة الأخطاء غير المتوقعة. يسجّل التفاصيل الكاملة في سجلات الخادم،
/// لكنه يعيد للعميل رسالة عامة فقط مع معرّف التتبع، لأن تفاصيل الاستثناء (Stack trace، أسماء جداول)
/// قد تكشف معلومات تساعد المهاجم (OWASP: Security Misconfiguration).
/// </summary>
public sealed partial class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, title, detail) = exception switch
        {
            // تعديل متزامن لنفس السجل من مستخدمَين (rowversion)
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "تعارض في التعديل",
                "عدّل مستخدم آخر هذا السجل قبلك. أعد تحميل البيانات ثم حاول مجدداً."),

            // انتهاك فهرس فريد (2601/2627): سجل مكرر وصل في نفس اللحظة أو خارج نطاق رؤية المستخدم
            DbUpdateException { InnerException: SqlException { Number: 2601 or 2627 } } => (StatusCodes.Status409Conflict,
                "بيانات مكررة", "يوجد سجل آخر بنفس الرمز أو المفتاح."),
            // F7.1: طلب آخر بالمفتاح نفسه استولى على الحجز بعد انتهاء إيجار هذا الطلب، فأُلغيت معاملته دون أثر؛ نتيجة الطلب
            // الآخر تصل بإعادة الطلب بالمفتاح نفسه
            IdempotencyLeaseLostException => (StatusCodes.Status409Conflict, "العملية قيد التنفيذ",
                "نُفِّذ هذا الطلب بمحاولة أخرى بالمفتاح نفسه. أعد المحاولة بالمفتاح نفسه لتصلك نتيجته."),
            BadHttpRequestException => (StatusCodes.Status400BadRequest, "طلب غير صالح", "صيغة الطلب غير صحيحة."),
            OperationCanceledException => (499, "أُلغي الطلب", "ألغى العميل الطلب قبل اكتماله."),
            _ => (StatusCodes.Status500InternalServerError, "خطأ في الخادم",
                "حدث خطأ غير متوقع. تم تسجيله وسيُعالَج. استخدم رقم التتبع عند التواصل مع الدعم."),
        };

        if (status >= StatusCodes.Status500InternalServerError)
        {
            LogUnhandled(logger, httpContext.TraceIdentifier, exception);
        }

        httpContext.Response.StatusCode = status;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = title,
                Detail = detail,
            },
        });
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception for request {TraceId}")]
    private static partial void LogUnhandled(ILogger logger, string traceId, Exception exception);
}
