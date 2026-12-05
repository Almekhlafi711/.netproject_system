using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Integration.Domain.Outbound;

/// <summary>حالة مستند صادر إلى نظام الشركة.</summary>
public enum OutboundStatus
{
    /// <summary>ينتظر الإرسال أو إعادة المحاولة في موعدها.</summary>
    Pending = 0,

    /// <summary>قبله نظام الشركة وأعاد مرجعه.</summary>
    Accepted = 1,

    /// <summary>رفضه نظام الشركة لسبب في محتواه: لا إعادة آلية، يحتاج قرار المسؤول.</summary>
    Rejected = 2,

    /// <summary>استُنفدت المحاولات الآلية (النظام غير متاح طويلاً): يحتاج إعادة يدوية.</summary>
    Failed = 3,
}

/// <summary>
/// مستند صادر من المنصة إلى نظام شركة (ADR-0004): فاتورة، سند، مرتجع، حركة مخزون، مصروف... يُحفظ بحمولته كما ستُرسل
/// وبصمتها، فيُعرف دائماً ما أُرسل بالضبط. معرّف المستند عندنا هو مفتاح منع التكرار هناك، فإعادة الإرسال بعد انقطاع لا
/// تُرحِّل مرتين. الفشل المؤقت يُعاد بتأخير متزايد، والرفض لسبب في المحتوى يتوقف حتى يقرر المسؤول.
/// </summary>
[NotAudited("طابور الرفع إلى الـ ERP: حالة الإرسال ومحاولاته، والمستند نفسه مدقق في وحدته")]
public sealed class OutboundDocument : AggregateRoot
{
    public const int TargetSystemMaxLength = 20;
    public const int PathMaxLength = 100;
    public const int DocumentTypeMaxLength = 40;
    public const int DocumentNumberMaxLength = 60;
    public const int ReferenceMaxLength = 100;
    public const int ErrorMaxLength = 1000;

    /// <summary>بعد هذا العدد من المحاولات الفاشلة المتتالية يتوقف الإرسال الآلي (قرابة يومين بجدول التأخير).</summary>
    public const int MaxAttempts = 12;

    private OutboundDocument(Guid id)
        : base(id)
    {
    }

    private OutboundDocument()
    {
    }

    public Guid CompanyId { get; private set; }

    /// <summary>نظام الشركة المستقبل.</summary>
    public string TargetSystem { get; private set; } = null!;

    /// <summary>مسار المورد في عقد النظام المستقبل.</summary>
    public string Path { get; private set; } = null!;

    /// <summary>نوع المستند.</summary>
    public string DocumentType { get; private set; } = null!;

    /// <summary>معرّف المستند عندنا، ومفتاح منع التكرار في نظام الشركة.</summary>
    public Guid DocumentId { get; private set; }

    /// <summary>رقم المستند الرسمي.</summary>
    public string DocumentNumber { get; private set; } = null!;

    /// <summary>الحمولة كما تُرسل (JSON).</summary>
    public string PayloadJson { get; private set; } = null!;

    /// <summary>بصمة SHA-256 للحمولة: دليل على ما أُرسل بالضبط.</summary>
    public string PayloadSha256 { get; private set; } = null!;

    public OutboundStatus Status { get; private set; }

    /// <summary>عدد محاولات الإرسال منذ آخر إعادة يدوية.</summary>
    public int Attempts { get; private set; }

    /// <summary>وقت دخول الطابور (UTC).</summary>
    public DateTime CreatedAtUtc { get; private set; }

    /// <summary>موعد المحاولة التالية (UTC).</summary>
    public DateTime NextAttemptAtUtc { get; private set; }

    /// <summary>وقت آخر محاولة (UTC).</summary>
    public DateTime? LastAttemptAtUtc { get; private set; }

    /// <summary>وقت القبول (UTC).</summary>
    public DateTime? AcceptedAtUtc { get; private set; }

    /// <summary>مرجع المستند في نظام الشركة (رقم القيد مثلاً).</summary>
    public string? ExternalReference { get; private set; }

    /// <summary>آخر خطأ أو سبب رفض.</summary>
    public string? LastError { get; private set; }

    public static OutboundDocument Create(
        Guid companyId, string targetSystem, string path, string documentType, Guid documentId, string documentNumber,
        string payloadJson, string payloadSha256, DateTime nowUtc) => new(SequentialGuid.New())
        {
            CompanyId = companyId,
            TargetSystem = targetSystem,
            Path = path,
            DocumentType = documentType,
            DocumentId = documentId,
            DocumentNumber = documentNumber,
            PayloadJson = payloadJson,
            PayloadSha256 = payloadSha256,
            Status = OutboundStatus.Pending,
            CreatedAtUtc = nowUtc,
            NextAttemptAtUtc = nowUtc,
        };

    public void MarkAccepted(string externalReference, DateTime nowUtc)
    {
        Attempts++;
        LastAttemptAtUtc = nowUtc;
        Status = OutboundStatus.Accepted;
        AcceptedAtUtc = nowUtc;
        ExternalReference = Truncate(externalReference, ReferenceMaxLength);
        LastError = null;
    }

    /// <summary>رفض لسبب في المحتوى (بيانات ناقصة أو مخالفة): إعادة الإرسال كما هو ستُرفض مجدداً، فيتوقف.</summary>
    public void MarkRejected(string reason, DateTime nowUtc)
    {
        Attempts++;
        LastAttemptAtUtc = nowUtc;
        Status = OutboundStatus.Rejected;
        LastError = Truncate(reason, ErrorMaxLength);
    }

    /// <summary>فشل مؤقت (انقطاع، مهلة، خطأ خادم): موعد جديد بتأخير متزايد، ثم يتوقف بعد الحد الأقصى.</summary>
    public void MarkAttemptFailed(string error, DateTime nowUtc)
    {
        Attempts++;
        LastAttemptAtUtc = nowUtc;
        LastError = Truncate(error, ErrorMaxLength);
        if (Attempts >= MaxAttempts)
        {
            Status = OutboundStatus.Failed;
            return;
        }

        NextAttemptAtUtc = nowUtc + DelayAfter(Attempts);
    }

    /// <summary>إعادة يدوية لمستند مرفوض أو متوقف: دورة محاولات جديدة كاملة تبدأ الآن.</summary>
    public Result Retry(DateTime nowUtc)
    {
        if (Status is not (OutboundStatus.Rejected or OutboundStatus.Failed))
        {
            return Result.Failure(IntegrationErrors.OutboundNotRetryable);
        }

        Status = OutboundStatus.Pending;
        Attempts = 0;
        NextAttemptAtUtc = nowUtc;
        return Result.Success();
    }

    /// <summary>
    /// التأخير بعد كل محاولة فاشلة: دقيقة، 5، 15، 30، ساعة، ساعتان، 4، ثم 6 ساعات. قصير في البداية لأن أغلب الانقطاعات
    /// لحظية، وطويل بعدها حتى لا نُغرق نظاماً متعطلاً بالطلبات.
    /// </summary>
    public static TimeSpan DelayAfter(int attempts) => attempts switch
    {
        <= 1 => TimeSpan.FromMinutes(1),
        2 => TimeSpan.FromMinutes(5),
        3 => TimeSpan.FromMinutes(15),
        4 => TimeSpan.FromMinutes(30),
        5 => TimeSpan.FromHours(1),
        6 => TimeSpan.FromHours(2),
        7 => TimeSpan.FromHours(4),
        _ => TimeSpan.FromHours(6),
    };

    private static string Truncate(string value, int max) => value.Length > max ? value[..max] : value;
}
