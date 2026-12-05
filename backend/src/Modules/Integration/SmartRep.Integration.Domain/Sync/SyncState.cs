using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Integration.Domain.Sync;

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

    /// <summary>
    /// آخر وقت تعديل في المصدر شمله أول تشغيل اكتمل للمسار (F3.14): ما عُدِّل حتى هذا الوقت كان عند الشركة قبل أن تصل إليه المنصة،
    /// فهو من التحميل الأول ولو وصل لاحقاً لأنه رُفض أول مرة؛ وما بعده تغيير جديد. فارغ قبل اكتمال أول تشغيل (وعندها كل سجل من
    /// التحميل الأول)، وكذلك لمسار اكتمل أول تشغيل له قبل F3.14 أو بلا سجلات (فلا شيء بعده من التحميل الأول).
    /// </summary>
    public DateTime? BulkLoadThroughUtc { get; private set; }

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

    /// <summary>حد التحميل الأول لسياق الدفعة: قبل اكتمال أول تشغيل كل سجل منه.</summary>
    public DateTime? BulkLoadThrough => LastSuccessAtUtc is null ? DateTime.MaxValue : BulkLoadThroughUtc;

    /// <summary>نجاح التشغيل: تتقدم نقطة المزامنة إلى ما حسبه <see cref="SyncWatermark.Next"/>.</summary>
    /// <param name="watermarkUtc">نقطة المزامنة الجديدة.</param>
    /// <param name="maxModifiedUtc">أحدث وقت تعديل في المصدر جلبه التشغيل؛ يصير حد التحميل الأول إن كان هذا أول تشغيل يكتمل.</param>
    /// <param name="withErrors">رُفضت بعض السجلات.</param>
    /// <param name="nowUtc">الآن.</param>
    public void RecordCompleted(DateTime? watermarkUtc, DateTime? maxModifiedUtc, bool withErrors, DateTime nowUtc)
    {
        if (LastSuccessAtUtc is null)
        {
            BulkLoadThroughUtc = maxModifiedUtc;
        }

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
