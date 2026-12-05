using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Integration.Domain.Sync;

/// <summary>نتيجة تشغيل مزامنة.</summary>
public enum SyncRunStatus
{
    /// <summary>جارٍ الآن.</summary>
    Running = 0,

    /// <summary>اكتمل وطُبِّقت كل السجلات.</summary>
    Succeeded = 1,

    /// <summary>اكتمل، لكن بعض السجلات رُفضت وستُعاد في التشغيل التالي.</summary>
    CompletedWithErrors = 2,

    /// <summary>توقف (نظام الشركة غير متاح مثلاً)، ولم تتقدم نقطة المزامنة.</summary>
    Failed = 3,
}

/// <summary>
/// حالة مزامنة نوع بيانات واحد لشركة واحدة (مثل «عملاء الشركة أ»): إلى أين وصلنا، ومتى نجحنا آخر مرة، وهل هي مفعّلة.
/// نقطة المزامنة (<see cref="WatermarkUtc"/>) لا تتقدم إلا بعد نجاح الحفظ، ولا تتجاوز أقدم سجل فشل تطبيقه،
/// فلا يضيع سجل أبداً.
/// </summary>
[NotAudited("نقطة المزامنة لكل مسار: حالة تقنية تتقدم مع كل تشغيل")]
public sealed class SyncState : AggregateRoot
{
    public const int FeedMaxLength = 60;
    public const int ErrorMaxLength = 1000;

    private SyncState(Guid id)
        : base(id)
    {
    }

    private SyncState()
    {
    }

    public Guid CompanyId { get; private set; }

    /// <summary>اسم مسار المزامنة، مثل <c>crm.customers</c>.</summary>
    public string Feed { get; private set; } = null!;

    /// <summary>نظام الشركة المصدر.</summary>
    public string SourceSystem { get; private set; } = null!;

    /// <summary>أحدث وقت تعديل طُبِّق بنجاح من المصدر (UTC)؛ التشغيل التالي يطلب ما تغيّر بعده. فارغ = مزامنة كاملة.</summary>
    public DateTime? WatermarkUtc { get; private set; }

    /// <summary>المعطّل لا يعمل آلياً ولا يدوياً حتى يُفعَّل.</summary>
    public bool IsEnabled { get; private set; }

    /// <summary>آخر تشغيل.</summary>
    public Guid? LastRunId { get; private set; }

    /// <summary>وقت آخر تشغيل (UTC).</summary>
    public DateTime? LastRunAtUtc { get; private set; }

    /// <summary>وقت آخر تشغيل ناجح (UTC): مقياس حداثة النسخة المحلية.</summary>
    public DateTime? LastSuccessAtUtc { get; private set; }

    /// <summary>نتيجة آخر تشغيل؛ فارغة إن لم يعمل المسار بعد.</summary>
    public SyncRunStatus? LastStatus { get; private set; }

    /// <summary>آخر رسالة خطأ.</summary>
    public string? LastError { get; private set; }

    /// <summary>عدد مرات الفشل المتتالية؛ يُصفَّر عند أول نجاح.</summary>
    public int ConsecutiveFailures { get; private set; }

    public static SyncState Create(Guid companyId, string feed, string sourceSystem) => new(SequentialGuid.New())
    {
        CompanyId = companyId,
        Feed = feed,
        SourceSystem = sourceSystem,
        IsEnabled = true,
    };

    public void RecordStarted(Guid runId, DateTime nowUtc)
    {
        LastRunId = runId;
        LastRunAtUtc = nowUtc;
        LastStatus = SyncRunStatus.Running;
    }

    /// <summary>نجاح التشغيل: تتقدم نقطة المزامنة إلى ما حسبه <see cref="SyncWatermark.Next"/>.</summary>
    public void RecordCompleted(DateTime? watermarkUtc, bool withErrors, DateTime nowUtc)
    {
        WatermarkUtc = watermarkUtc;
        LastSuccessAtUtc = nowUtc;
        LastStatus = withErrors ? SyncRunStatus.CompletedWithErrors : SyncRunStatus.Succeeded;
        LastError = null;
        ConsecutiveFailures = 0;
    }

    /// <summary>فشل التشغيل: نقطة المزامنة كما هي، فالتشغيل التالي يعيد من المكان نفسه.</summary>
    public void RecordFailed(string error)
    {
        LastStatus = SyncRunStatus.Failed;
        LastError = error.Length > ErrorMaxLength ? error[..ErrorMaxLength] : error;
        ConsecutiveFailures++;
    }

    public void SetEnabled(bool enabled) => IsEnabled = enabled;

    /// <summary>إعادة المزامنة كاملة من البداية (بعد تصحيح بيانات أو ربط نظام جديد). آمن لأن التطبيق آمن للتكرار.</summary>
    public void ResetWatermark() => WatermarkUtc = null;
}
