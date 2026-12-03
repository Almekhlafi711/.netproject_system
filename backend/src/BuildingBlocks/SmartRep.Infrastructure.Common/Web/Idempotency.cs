using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions.Security;

namespace SmartRep.Infrastructure.Common.Web;

/// <summary>نتيجة طلب سابق محفوظة لإعادتها عند تكرار نفس الطلب.</summary>
public sealed record IdempotentResponse(int StatusCode, string? Body);

/// <summary>
/// مخزن نتائج الطلبات حسب مفتاح عدم التكرار. تنفّذه وحدة الحوكمة بجدول في القاعدة،
/// حتى تبقى الحماية سارية بعد إعادة تشغيل الخادم.
/// </summary>
public interface IIdempotencyStore
{
    Task<IdempotentResponse?> GetAsync(Guid userId, string key, CancellationToken cancellationToken);

    Task SaveAsync(Guid userId, string key, string requestPath, IdempotentResponse response, CancellationToken cancellationToken);
}

/// <summary>
/// NFR-12: منع تكرار تنفيذ الطلب عند إعادة إرساله بعد انقطاع مؤقت.
///
/// السيناريو: المندوب يضغط «ترحيل الفاتورة»، فيصل الطلب للخادم ويُنفَّذ، لكن الرد يضيع بسبب ضعف الشبكة.
/// التطبيق يعيد الإرسال تلقائياً، وبدون هذه الحماية تُنشأ فاتورة ثانية مكررة.
/// الحل: الهاتف يرسل مفتاحاً فريداً للعملية في ترويسة <c>Idempotency-Key</c> ويبقى ثابتاً مع كل إعادة،
/// والخادم يعيد نفس النتيجة الأولى دون تنفيذ جديد.
/// </summary>
public sealed class IdempotencyFilter : IEndpointFilter
{
    public const string HeaderName = "Idempotency-Key";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var httpContext = context.HttpContext;
        var key = httpContext.Request.Headers[HeaderName].ToString();

        if (string.IsNullOrWhiteSpace(key) || key.Length > 100)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "مفتاح عدم التكرار مطلوب",
                detail: $"هذه العملية تتطلب ترويسة {HeaderName} فريدة لكل عملية (حتى 100 حرف).");
        }

        var currentUser = httpContext.RequestServices.GetRequiredService<ICurrentUser>();
        var store = httpContext.RequestServices.GetRequiredService<IIdempotencyStore>();

        // المفتاح مرتبط بالمستخدم: لا يستطيع مستخدم قراءة نتيجة طلب مستخدم آخر بتخمين مفتاحه
        var previous = await store.GetAsync(currentUser.UserId, key, httpContext.RequestAborted);
        if (previous is not null)
        {
            httpContext.Response.Headers["Idempotent-Replayed"] = "true";
            return Results.Content(previous.Body ?? string.Empty, "application/json", statusCode: previous.StatusCode);
        }

        var result = await next(context);

        // النتيجة المحددة النوع (Results<Created<T>, ProblemHttpResult>) تغلّف النتيجة الفعلية التي فيها الحالة والقيمة
        var actual = result;
        while (actual is INestedHttpResult nested)
        {
            actual = nested.Result;
        }

        // نحفظ النتائج الناجحة فقط؛ الطلب الفاشل يمكن إعادة محاولته بعد تصحيح السبب
        if (actual is IStatusCodeHttpResult { StatusCode: >= 200 and < 300 } statusResult)
        {
            // بنفس إعدادات JSON للواجهة (camelCase والتعدادات نصية)، فيطابق الرد المعاد الرد الأول حرفياً
            var json = httpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;
            var body = actual is IValueHttpResult valueResult ? JsonSerializer.Serialize(valueResult.Value, json) : null;
            await store.SaveAsync(
                currentUser.UserId,
                key,
                httpContext.Request.Path,
                new IdempotentResponse(statusResult.StatusCode ?? StatusCodes.Status200OK, body),
                httpContext.RequestAborted);
        }

        return result;
    }
}
