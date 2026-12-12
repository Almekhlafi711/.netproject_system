using SmartRep.SharedKernel.Domain;

namespace SmartRep.Governance.Domain.Records;

/// <summary>حالة حجز مفتاح عدم التكرار.</summary>
public enum IdempotencyState
{
    /// <summary>حُجز المفتاح والعملية تُنفَّذ الآن بإيجار محدود.</summary>
    InProgress = 0,

    /// <summary>التزمت العملية وادّعت الحجز في معاملتها، ولم يُحفظ ردها بعد (أو توقف الخادم قبل حفظه).</summary>
    Committed = 1,

    /// <summary>حُفظ الرد، ويُعاد كما هو لكل إعادة بالمفتاح نفسه والبصمة نفسها.</summary>
    Completed = 2,
}

/// <summary>
/// حجز مفتاح عدم التكرار (NFR-12، F7.1): يُكتب قبل تنفيذ العملية بإيجار، ويُدّعى داخل معاملة العملية نفسها، ثم يُحفظ رده.
/// المفتاح للمستخدم (لا يقرأ أحد رد غيره)، والمسار والبصمة يمنعان استعماله لطلب آخر. يُحذف بعد انتهاء صلاحيته.
/// </summary>
[NotAudited("ذاكرة تقنية لحجز الطلبات وردودها، تُحذف بعد انتهائها")]
public sealed class IdempotentRequest
{
    public const int KeyMaxLength = 100;
    public const int PathMaxLength = 300;
    public const int HashLength = 64;

    public Guid Id { get; init; }

    /// <summary>صاحب المفتاح: لا يُعاد رد محفوظ لمستخدم آخر.</summary>
    public Guid UserId { get; init; }

    /// <summary>المفتاح كما أرسله العميل في ترويسة Idempotency-Key.</summary>
    public required string Key { get; init; }

    /// <summary>مسار الطلب الأصلي: المفتاح نفسه على عملية أخرى يُرفض ولا يُعاد له رد هذه.</summary>
    public required string RequestPath { get; init; }

    /// <summary>بصمة SHA-256 للطريقة والمسار والجسم بصيغة موحدة: المفتاح نفسه بمحتوى آخر يُرفض.</summary>
    public required string RequestHash { get; init; }

    /// <summary>مرحلة الحجز: قيد التنفيذ، أو ملتزم بلا رد محفوظ، أو مكتمل برده.</summary>
    public IdempotencyState State { get; init; }

    /// <summary>رمز صاحب الإيجار الحالي: من يستولي على حجز منتهي الإيجار يأخذ رمزاً جديداً، فيفشل ادعاء صاحبه القديم.</summary>
    public Guid LeaseToken { get; init; }

    /// <summary>نهاية الإيجار (UTC): قبلها يُطلب من المكرر الانتظار، وبعدها يُستأنف التنفيذ (توقف الخادم قبل الالتزام).</summary>
    public DateTime LeaseExpiresAtUtc { get; init; }

    /// <summary>رمز حالة HTTP للرد الأصلي، بعد اكتماله.</summary>
    public int? StatusCode { get; init; }

    /// <summary>جسم الرد الأصلي، يُعاد كما هو إن تكرر الطلب بالمفتاح نفسه والبصمة نفسها.</summary>
    public string? ResponseBody { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    /// <summary>وقت حفظ الرد (UTC).</summary>
    public DateTime? CompletedAtUtc { get; init; }

    /// <summary>نهاية صلاحية الحجز كله: بعدها يُحذف، والمفتاح نفسه يُعامل طلباً جديداً.</summary>
    public DateTime ExpiresAtUtc { get; init; }
}
