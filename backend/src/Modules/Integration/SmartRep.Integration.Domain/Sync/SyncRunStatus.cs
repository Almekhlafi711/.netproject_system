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
