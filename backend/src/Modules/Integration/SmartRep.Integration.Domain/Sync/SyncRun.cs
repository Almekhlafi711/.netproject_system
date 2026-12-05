using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Integration.Domain.Sync;

/// <summary>
/// سجل تشغيل مزامنة واحد بأعداده: ما جُلب وما أُضيف وما حُدّث وما عُطّل وما لم يتغير وما فشل، والمدة. هو دليل المسؤول
/// على أن النسخة المحلية مطابقة لنظام الشركة، ومصدر لوحة حالة التكامل.
/// </summary>
[NotAudited("سجل تشغيل المزامنة بأعداده هو أثرها نفسه، وما غيّرته مدقق باسم system:erp-sync")]
public sealed class SyncRun : Entity
{
    public const int TriggerMaxLength = 100;

    private SyncRun(Guid id)
        : base(id)
    {
    }

    private SyncRun()
    {
    }

    public Guid CompanyId { get; private set; }

    /// <summary>اسم مسار المزامنة.</summary>
    public string Feed { get; private set; } = null!;

    /// <summary>نظام الشركة المصدر.</summary>
    public string SourceSystem { get; private set; } = null!;

    /// <summary>من شغّله: المجدول، أو اسم المستخدم عند التشغيل اليدوي.</summary>
    public string TriggeredBy { get; private set; } = null!;

    /// <summary>وقت البدء (UTC).</summary>
    public DateTime StartedAtUtc { get; private set; }

    /// <summary>وقت الانتهاء (UTC).</summary>
    public DateTime? FinishedAtUtc { get; private set; }

    public SyncRunStatus Status { get; private set; }

    /// <summary>بداية النافذة المطلوبة من المصدر (نقطة المزامنة ناقص التداخل)؛ فارغ = مزامنة كاملة.</summary>
    public DateTime? SinceUtc { get; private set; }

    /// <summary>نقطة المزامنة بعد التشغيل.</summary>
    public DateTime? WatermarkAfterUtc { get; private set; }

    /// <summary>عدد الصفحات المجلوبة.</summary>
    public int Pages { get; private set; }

    /// <summary>عدد السجلات المجلوبة.</summary>
    public int Fetched { get; private set; }

    /// <summary>سجلات جديدة أُضيفت للنسخة المحلية.</summary>
    public int Created { get; private set; }

    /// <summary>سجلات موجودة حُدّثت.</summary>
    public int Updated { get; private set; }

    /// <summary>سجلات عُطّلت لأنها عُطّلت في المصدر.</summary>
    public int Deactivated { get; private set; }

    /// <summary>سجلات وصلت ولم يتغير فيها شيء (إعادة نافذة التداخل غالباً).</summary>
    public int Unchanged { get; private set; }

    /// <summary>سجلات فشل تطبيقها (تفاصيلها في أخطاء المزامنة).</summary>
    public int Failed { get; private set; }

    /// <summary>سبب فشل التشغيل كله.</summary>
    public string? Error { get; private set; }

    public static SyncRun Start(Guid companyId, string feed, string sourceSystem, string triggeredBy, DateTime? sinceUtc, DateTime nowUtc) =>
        new(SequentialGuid.New())
        {
            CompanyId = companyId,
            Feed = feed,
            SourceSystem = sourceSystem,
            TriggeredBy = triggeredBy.Length > TriggerMaxLength ? triggeredBy[..TriggerMaxLength] : triggeredBy,
            SinceUtc = sinceUtc,
            StartedAtUtc = nowUtc,
            Status = SyncRunStatus.Running,
        };

    public void AddPage(int fetched, int created, int updated, int deactivated, int unchanged, int failed)
    {
        Pages++;
        Fetched += fetched;
        Created += created;
        Updated += updated;
        Deactivated += deactivated;
        Unchanged += unchanged;
        Failed += failed;
    }

    public void Complete(DateTime? watermarkAfterUtc, DateTime nowUtc)
    {
        WatermarkAfterUtc = watermarkAfterUtc;
        FinishedAtUtc = nowUtc;
        Status = Failed > 0 ? SyncRunStatus.CompletedWithErrors : SyncRunStatus.Succeeded;
    }

    public void Fail(string error, DateTime nowUtc)
    {
        FinishedAtUtc = nowUtc;
        Status = SyncRunStatus.Failed;
        Error = error.Length > SyncState.ErrorMaxLength ? error[..SyncState.ErrorMaxLength] : error;
    }
}
