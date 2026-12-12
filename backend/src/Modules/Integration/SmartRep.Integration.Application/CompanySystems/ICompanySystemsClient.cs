using SmartRep.Application.Abstractions.Integration;

namespace SmartRep.Integration.Application.CompanySystems;

// ============================================================================
// المنفذ إلى أنظمة الشركة (ADR-0004، عقد التكامل v1) — نمط Ports & Adapters.
// هذا ما تحتاجه المنصة من أي نظام شركة: جلب ما تغيّر صفحة صفحة، وإرسال مستند بمفتاح منع تكرار، وفحص الاتصال.
// المحوّل الحالي يخاطب العقد عبر HTTP (والمحاكي يلتزم به)؛ وعند معرفة النظام الحقيقي يُكتب محوّل له فقط.
// ============================================================================

/// <summary>طلب صفحة تغييرات: ما عُدِّل بعد <see cref="SinceUtc"/> (أو الكل إن كان فارغاً)، متابعةً من <see cref="Cursor"/>.</summary>
public sealed record ChangeQuery(DateTime? SinceUtc, string? Cursor, int Limit);

/// <summary>صفحة تغييرات مرتبة تصاعدياً بوقت التعديل. <see cref="NextCursor"/> فارغ في آخر صفحة.</summary>
public sealed record ChangePage<TRecord>(IReadOnlyList<TRecord> Items, string? NextCursor)
    where TRecord : ExternalRecord;

/// <summary>نتيجة إرسال مستند.</summary>
public enum SendOutcomeKind
{
    /// <summary>قُبل (أو كان مقبولاً من قبل بالمفتاح نفسه) وعاد مرجعه.</summary>
    Accepted = 0,

    /// <summary>رُفض لسبب في محتواه: لا فائدة من إعادته كما هو.</summary>
    Rejected = 1,

    /// <summary>فشل مؤقت (انقطاع، مهلة، خطأ في خادم الشركة): يُعاد لاحقاً.</summary>
    TransientFailure = 2,
}

public sealed record SendOutcome(SendOutcomeKind Kind, string? ExternalReference, string? Error)
{
    public static SendOutcome Accepted(string externalReference) => new(SendOutcomeKind.Accepted, externalReference, null);

    public static SendOutcome Rejected(string reason) => new(SendOutcomeKind.Rejected, null, reason);

    public static SendOutcome Transient(string error) => new(SendOutcomeKind.TransientFailure, null, error);
}

/// <summary>حالة الاتصال بنظام شركة.</summary>
public sealed record SystemHealth(string System, bool Configured, bool Reachable, int? LatencyMs, string? Error);

/// <summary>تعذر الوصول إلى نظام شركة أثناء الجلب (انقطاع، مهلة، قاطع دائرة مفتوح، أو رد غير صالح).</summary>
public sealed class CompanySystemException(string system, string message, Exception? inner = null)
    : Exception($"تعذر الوصول إلى نظام «{system}»: {message}", inner)
{
    public string System { get; } = system;
}

public interface ICompanySystemsClient
{
    /// <summary>هل ضُبط اتصال هذا النظام؟ غير المضبوط لا يُزامَن ولا يُرسل إليه، ويظهر كذلك في لوحة التكامل.</summary>
    bool IsConfigured(string system);

    /// <summary>صفحة تغييرات من مورد. يرمي <see cref="CompanySystemException"/> عند تعذر الوصول.</summary>
    Task<ChangePage<TRecord>> GetChangesAsync<TRecord>(string system, string resource, ChangeQuery query, CancellationToken cancellationToken)
        where TRecord : ExternalRecord;

    /// <summary>إرسال مستند. لا يرمي أبداً: كل النتائج (القبول والرفض والفشل المؤقت) في <see cref="SendOutcome"/>.</summary>
    Task<SendOutcome> SendAsync(string system, string path, Guid idempotencyKey, string payloadJson, CancellationToken cancellationToken);

    /// <summary>فحص اتصال خفيف بمهلة قصيرة.</summary>
    Task<SystemHealth> CheckAsync(string system, CancellationToken cancellationToken);

    /// <summary>
    /// قراءة سجل واحد (<c>GET {path}</c>) لا صفحة تغييرات، مثل الرصيد اللحظي لعميل (F7.5). يرمي <see cref="CompanySystemException"/>
    /// عند تعذر الوصول أو رد غير ناجح. المحوّل الذي لا يدعمها يرفض صراحةً، فيعامل المستدعي ذلك كتعذّر.
    /// </summary>
    Task<TResponse> GetAsync<TResponse>(string system, string path, CancellationToken cancellationToken)
        where TResponse : class =>
        throw new CompanySystemException(system, "المحوّل لا يدعم قراءة سجل واحد");
}
