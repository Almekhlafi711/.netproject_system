namespace SmartRep.Integration.Application.Sync;

/// <summary>
/// جدولة تشغيل مزامنة في الخلفية. التشغيل اليدوي لا ينتظر انتهاء المزامنة داخل الطلب (قد تستغرق دقائق في أول ربط)،
/// بل يضعها في طابور المهام ويعود فوراً، ونتيجتها تظهر في سجل التشغيلات.
/// </summary>
public interface ISyncJobScheduler
{
    /// <summary>مسار واحد، أو كل المسارات بالترتيب إن كان <paramref name="feed"/> فارغاً، لشركة واحدة.</summary>
    void Enqueue(Guid companyId, string? feed, string triggeredBy);
}
