namespace SmartRep.Application.Abstractions.Integration;

/// <summary>سياق الدفعة: الشركة التي تُزامَن، والنظام المصدر، ووقت التطبيق الموحد لكل سجلات الدفعة، وحد التحميل الأول للمسار.</summary>
/// <param name="CompanyId">الشركة التي تُزامَن.</param>
/// <param name="SourceSystem">نظام الشركة المصدر.</param>
/// <param name="NowUtc">وقت التطبيق الموحد لكل سجلات الدفعة.</param>
/// <param name="BulkLoadThroughUtc">
/// آخر وقت تعديل في المصدر يدخل في التحميل الأول للمسار (F3.14): ما عُدِّل في المصدر حتى هذا الوقت كان عند الشركة قبل أن تصل
/// إليه المنصة، ولو وصل لاحقاً لأنه رُفض أول مرة. وقبل أن يكتمل أول تشغيل للمسار فكل سجل منه. فارغ = لا شيء بعد الآن من التحميل الأول.
/// </param>
public sealed record ReplicaContext(Guid CompanyId, string SourceSystem, DateTime NowUtc, DateTime? BulkLoadThroughUtc = null)
{
    /// <summary>هل السجل الذي عُدِّل في المصدر في هذا الوقت من التحميل الأول، لا تغيير جاء بعده؟</summary>
    public bool IsBulkLoad(DateTime sourceModifiedAtUtc) => BulkLoadThroughUtc is { } through && sourceModifiedAtUtc <= through;
}
