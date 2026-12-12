using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmartRep.Application.Abstractions.Security;

namespace SmartRep.Infrastructure.Common.Web;

/// <summary>نتيجة طلب سابق محفوظة لإعادتها عند تكرار نفس الطلب.</summary>
public sealed record IdempotentResponse(int StatusCode, string? Body);

/// <summary>ما وجده الحجز عند محاولة حجز المفتاح.</summary>
public enum ReservationOutcome
{
    /// <summary>حُجز المفتاح لهذا الطلب (جديداً، أو باستيلاء على حجز انتهى إيجاره قبل الالتزام): نفّذ.</summary>
    Started = 0,

    /// <summary>اكتمل الطلب نفسه من قبل: أعد رده المحفوظ.</summary>
    Replay = 1,

    /// <summary>المفتاح لطلب آخر (مسار أو بصمة مختلفة): ارفض بلا أثر.</summary>
    KeyReused = 2,

    /// <summary>الطلب نفسه يُنفَّذ الآن وإيجاره ساري: انتظر وأعد.</summary>
    InProgress = 3,

    /// <summary>التزمت العملية ولم يُحفظ ردها (توقف الخادم بينهما): الحجز لهذا الطلب الآن ليسترجع النتيجة لا ليعيد الأثر.</summary>
    CommittedWithoutResponse = 4,
}

/// <summary>نتيجة الحجز. <see cref="Id"/> و<see cref="Token"/> لصاحب الإيجار في <see cref="ReservationOutcome.Started"/> و<see cref="ReservationOutcome.CommittedWithoutResponse"/>.</summary>
public sealed record Reservation(ReservationOutcome Outcome, Guid Id, Guid Token, IdempotentResponse? Response, TimeSpan RetryAfter)
{
    public static Reservation Replayed(IdempotentResponse response) => new(ReservationOutcome.Replay, Guid.Empty, Guid.Empty, response, TimeSpan.Zero);

    public static Reservation Reused() => new(ReservationOutcome.KeyReused, Guid.Empty, Guid.Empty, null, TimeSpan.Zero);

    public static Reservation Busy(TimeSpan retryAfter) => new(ReservationOutcome.InProgress, Guid.Empty, Guid.Empty, null, retryAfter);
}

/// <summary>
/// مخزن حجز المفاتيح وردودها (F7.1). تنفّذه وحدة الحوكمة بجدول في القاعدة، حتى تبقى الحماية سارية بعد إعادة تشغيل الخادم.
/// الحجز والإكمال والإفلات في معاملات قصيرة مستقلة؛ والادعاء وحده داخل معاملة العملية.
/// </summary>
public interface IIdempotencyStore
{
    /// <summary>يحجز المفتاح للطلب ذي البصمة المعطاة، أو يخبر بما وجده.</summary>
    Task<Reservation> ReserveAsync(Guid userId, string key, string requestPath, string requestHash, CancellationToken cancellationToken);

    /// <summary>
    /// داخل معاملة العملية، قبل التزامها: يثبت أن الحجز ما زال لصاحب هذا الإيجار ويعلّمه «ملتزماً». إن استولى عليه طلب آخر
    /// يرمي <see cref="IdempotencyLeaseLostException"/> فتُلغى المعاملة كلها، فلا تلتزم عمليتان بمفتاح واحد.
    /// </summary>
    Task ClaimAsync(Guid id, Guid token, DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>يحفظ الرد لصاحب الإيجار (لا يكتب فوق حجز استولى عليه غيره).</summary>
    Task CompleteAsync(Guid id, Guid token, IdempotentResponse response, CancellationToken cancellationToken);

    /// <summary>يفلت حجزاً لم يلتزم (فشل الطلب أو أُلغي): إعادة الطلب بعد تصحيح سببه تنفّذه من جديد.</summary>
    Task ReleaseAsync(Guid id, Guid token, CancellationToken cancellationToken);
}

/// <summary>ضاع إيجار الحجز لطلب آخر بالمفتاح نفسه قبل أن تلتزم العملية: تُلغى المعاملة دون أثر.</summary>
public sealed class IdempotencyLeaseLostException()
    : Exception("استولى طلب آخر بالمفتاح نفسه على الحجز قبل التزام العملية؛ أُلغيت هذه المحاولة دون أثر.");

/// <summary>
/// الحجز الجاري في هذا الطلب (نطاقه طلب HTTP). وحدات العمل تستدعي <see cref="ClaimAsync"/> داخل معاملتها قبل الالتزام؛
/// ولا شيء يحدث إن لم يكن الطلب مفتاحياً (عمليات الخلفية مثل أثر الاعتماد).
/// </summary>
public sealed class IdempotencyScope(IServiceProvider services)
{
    private (Guid Id, Guid Token)? _current;

    public bool IsActive => _current.HasValue;

    internal void Begin(Guid id, Guid token) => _current = (id, token);

    internal void End() => _current = null;

    public async Task ClaimAsync(DbTransaction transaction, CancellationToken cancellationToken)
    {
        if (_current is not { } current)
        {
            return;
        }

        // يُدّعى في كل محاولة للمعاملة: إن أُلغيت محاولة وأُعيدت (تعارض متزامن أو خطأ عابر) عاد الحجز «قيد التنفيذ» معها
        await services.GetRequiredService<IIdempotencyStore>().ClaimAsync(current.Id, current.Token, transaction, cancellationToken);
    }
}

/// <summary>
/// علامة على نقطة تحمل هوية مستند ثابتة (DocumentId بقيد فريد): إن التزمت العملية وضاع ردها قبل حفظه، فإعادة تنفيذها
/// آمنة لأنها تجد المستند الأول وتعيده دون أثر جديد. النقطة بلا هذه العلامة تُرد في هذه الحالة النادرة بـ 409 صريح.
/// </summary>
public sealed class DocumentIdentityMetadata
{
    public static readonly DocumentIdentityMetadata Instance = new();
}

/// <summary>
/// NFR-12، F7.1: منع تكرار التنفيذ عند إعادة إرسال الطلب.
///
/// السيناريو: المندوب يضغط «ترحيل الفاتورة»، فيصل الطلب ويُنفَّذ لكن الرد يضيع؛ أو يضغط مرتين؛ أو يتوقف الخادم في المنتصف.
/// الهاتف يرسل مفتاحاً فريداً للعملية في ترويسة <c>Idempotency-Key</c> ويبقى ثابتاً مع كل إعادة.
///
/// السلوك: المفتاح يُحجز قبل التنفيذ بإيجار، ببصمة الطلب (الطريقة والمسار والجسم بصيغة موحدة):
/// <list type="bullet">
/// <item>مكتمل بالبصمة نفسها ← الرد الأصلي (الحالة والجسم) مع <c>Idempotent-Replayed: true</c>.</item>
/// <item>مكتمل أو جارٍ ببصمة أو مسار آخر ← 422 «المفتاح مستعمل لطلب آخر» بلا أثر.</item>
/// <item>جارٍ وإيجاره ساري ← 409 «قيد التنفيذ» مع <c>Retry-After</c>.</item>
/// <item>جارٍ وانتهى إيجاره (توقف الخادم قبل الالتزام) ← يُستأنف التنفيذ؛ وصاحب الإيجار القديم يفشل ادعاؤه فلا يلتزم.</item>
/// <item>ملتزم بلا رد (توقف بعد الالتزام) ← يُعاد التنفيذ في النقاط ذات هوية المستند فيعيد المستند الأول، وإلا 409 صريح.</item>
/// </list>
/// التفويض (الصلاحية والمستخدم النشط) يسبق هذا المرشح، فلا يُعاد رد محفوظ لمن لم يعد مخولاً.
/// </summary>
public sealed class IdempotencyFilter : IEndpointFilter
{
    public const string HeaderName = "Idempotency-Key";
    public const string ReplayedHeader = "Idempotent-Replayed";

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

        var services = httpContext.RequestServices;
        var currentUser = services.GetRequiredService<ICurrentUser>();
        var store = services.GetRequiredService<IIdempotencyStore>();
        var path = httpContext.Request.Path.Value ?? string.Empty;
        var hash = await RequestFingerprint.ComputeAsync(httpContext.Request, httpContext.RequestAborted);

        var reservation = await store.ReserveAsync(currentUser.UserId, key, path, hash, httpContext.RequestAborted);
        switch (reservation.Outcome)
        {
            case ReservationOutcome.Replay:
                httpContext.Response.Headers[ReplayedHeader] = "true";
                return Results.Content(reservation.Response!.Body ?? string.Empty, "application/json", statusCode: reservation.Response.StatusCode);
            case ReservationOutcome.KeyReused:
                return Results.Problem(
                    statusCode: StatusCodes.Status422UnprocessableEntity,
                    title: "المفتاح مستعمل لطلب آخر",
                    detail: "مفتاح عدم التكرار هذا أُرسل من قبل مع طلب مختلف (عملية أو محتوى آخر). أنشئ مفتاحاً جديداً لكل عملية جديدة.",
                    extensions: new Dictionary<string, object?> { ["code"] = "Idempotency.KeyReused" });
            case ReservationOutcome.InProgress:
                httpContext.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(reservation.RetryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "العملية قيد التنفيذ",
                    detail: "وصل هذا الطلب من قبل وما زال يُنفَّذ. أعد المحاولة بعد لحظات بالمفتاح نفسه لتصلك نتيجته.",
                    extensions: new Dictionary<string, object?> { ["code"] = "Idempotency.InProgress" });
            case ReservationOutcome.CommittedWithoutResponse when httpContext.GetEndpoint()?.Metadata.GetMetadata<DocumentIdentityMetadata>() is null:
                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "نُفّذت العملية ولم يُحفظ ردها",
                    detail: "التزمت هذه العملية قبل توقف الخادم ولم يُحفظ ردها. لم تُنفَّذ مرة ثانية؛ راجع القائمة لترى نتيجتها.",
                    extensions: new Dictionary<string, object?> { ["code"] = "Idempotency.CommittedWithoutResponse" });
        }

        var scope = services.GetRequiredService<IdempotencyScope>();
        if (reservation.Outcome == ReservationOutcome.Started)
        {
            scope.Begin(reservation.Id, reservation.Token);
        }

        object? result;
        try
        {
            result = await next(context);
        }
        catch
        {
            scope.End();
            await store.ReleaseAsync(reservation.Id, reservation.Token, CancellationToken.None);
            throw;
        }

        scope.End();

        // النتيجة المحددة النوع (Results<Created<T>, ProblemHttpResult>) تغلّف النتيجة الفعلية التي فيها الحالة والقيمة
        var actual = result;
        while (actual is INestedHttpResult nested)
        {
            actual = nested.Result;
        }

        if (actual is IStatusCodeHttpResult { StatusCode: >= 200 and < 300 } statusResult)
        {
            // بنفس إعدادات JSON للواجهة (camelCase والتعدادات نصية)، فيطابق الرد المعاد الرد الأول حرفياً
            var json = services.GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;
            var body = actual is IValueHttpResult valueResult ? JsonSerializer.Serialize(valueResult.Value, json) : null;
            await store.CompleteAsync(
                reservation.Id, reservation.Token, new IdempotentResponse(statusResult.StatusCode ?? StatusCodes.Status200OK, body), CancellationToken.None);
        }
        else
        {
            // الطلب المرفوض لم يلتزم: يُفلت الحجز فتُعاد المحاولة بعد تصحيح السبب
            await store.ReleaseAsync(reservation.Id, reservation.Token, CancellationToken.None);
        }

        return result;
    }
}

/// <summary>
/// بصمة الطلب: SHA-256 للطريقة والمسار (بحروف صغيرة) والجسم بصيغة موحدة (أسماء الحقول بحروف صغيرة ومرتبة، بلا مسافات).
/// فالطلب نفسه بترتيب حقول آخر أو مسافات أخرى بصمته واحدة، والقيم المختلفة بصمتها مختلفة.
/// </summary>
public static class RequestFingerprint
{
    public static async Task<string> ComputeAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var body = string.Empty;
        if (request.Body.CanSeek)
        {
            request.Body.Position = 0;
            using var reader = new StreamReader(request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            body = await reader.ReadToEndAsync(cancellationToken);
            request.Body.Position = 0;
        }

        return Compute(request.Method, request.Path.Value ?? string.Empty, body);
    }

    public static string Compute(string method, string path, string body)
    {
        string canonical;
        try
        {
            canonical = string.IsNullOrWhiteSpace(body) ? string.Empty : Canonical(JsonNode.Parse(body))?.ToJsonString() ?? "null";
        }
        catch (JsonException)
        {
            canonical = body;
        }

        var text = $"{method.ToUpperInvariant()}\n{path.ToLowerInvariant()}\n{canonical}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private static JsonNode? Canonical(JsonNode? node) => node switch
    {
        JsonObject obj => new JsonObject(obj
            .OrderBy(p => p.Key.ToLowerInvariant(), StringComparer.Ordinal)
            .Select(p => KeyValuePair.Create(p.Key.ToLowerInvariant(), Canonical(p.Value)))),
        JsonArray array => new JsonArray(array.Select(Canonical).ToArray()),
        null => null,
        _ => JsonNode.Parse(node.ToJsonString()),
    };
}

public static class IdempotencyPipeline
{
    /// <summary>
    /// يحفظ جسم الطلب المفتاحي في الذاكرة قبل ربطه، فيقرأه مرشح عدم التكرار ليحسب بصمته. يُستدعى قبل نقاط الـ API.
    /// </summary>
    public static IApplicationBuilder UseIdempotencyBuffering(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            if (HttpMethods.IsPost(context.Request.Method) && context.Request.Headers.ContainsKey(IdempotencyFilter.HeaderName))
            {
                context.Request.EnableBuffering();
            }

            return next(context);
        });
}
