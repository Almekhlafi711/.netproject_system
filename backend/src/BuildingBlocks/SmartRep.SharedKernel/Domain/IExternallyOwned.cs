namespace SmartRep.SharedKernel.Domain;

/// <summary>
/// كيان «نسخة»: مصدره الرسمي نظام من أنظمة الشركة (ADR-0004)، وتحفظ المنصة نسخة منه للقراءة السريعة وتطبيق النطاق
/// والعمل الميداني دون اتصال. الحقول التي يملكها نظام الشركة لا تُعدَّل إلا عبر المزامنة، وحقول المنصة المحلية
/// (مثل النطاق الجغرافي للعميل) لا تمسها المزامنة أبداً.
///
/// تضيف القاعدة تلقائياً لكل كيان يطبّق هذه الواجهة: أطوال الأعمدة، وفهرساً فريداً على (الشركة، النظام، المعرّف الخارجي)
/// فلا يتكرر سجل مهما أُعيدت الدفعة نفسها.
/// </summary>
public interface IExternallyOwned
{
    /// <summary>معرّف السجل في نظام الشركة. فارغ لسجل أُنشئ محلياً قبل ربطه.</summary>
    string? ExternalId { get; }

    /// <summary>النظام المصدر (أحد <see cref="Integration.SourceSystems"/>).</summary>
    string? SourceSystem { get; }

    /// <summary>وقت آخر تغيير طُبِّق من نظام الشركة (UTC).</summary>
    DateTime? SyncedAtUtc { get; }

    /// <summary>وقت آخر تعديل للسجل في نظام الشركة (UTC). يُرفض تطبيق نسخة أقدم منه.</summary>
    DateTime? SourceModifiedAtUtc { get; }
}

/// <summary>قواعد مشتركة لتطبيق المزامنة على كيانات النسخ.</summary>
public static class ExternalOwnership
{
    public const int ExternalIdMaxLength = 64;

    /// <summary>
    /// هل النسخة الواردة أحدث من المحفوظة؟ المزامنة تعيد قراءة نافذة زمنية متداخلة عمداً (لالتقاط ما تأخر حفظه في
    /// المصدر)، فقد تصل نسخة قديمة بعد أحدث منها؛ تطبيقها حينها يعيد السجل إلى الوراء.
    /// </summary>
    public static bool IsNewer(DateTime? currentSourceModifiedUtc, DateTime incomingModifiedUtc) =>
        currentSourceModifiedUtc is null || incomingModifiedUtc > currentSourceModifiedUtc.Value;

    /// <summary>الكيان مربوط بسجل آخر (أو بنظام آخر)، فلا تُطبَّق عليه هذه النسخة.</summary>
    public static bool IsLinkedElsewhere(this IExternallyOwned entity, string externalId, string sourceSystem) =>
        entity.ExternalId is not null && (entity.ExternalId != externalId || entity.SourceSystem != sourceSystem);

    /// <summary>الكيان مربوط ونسخته المحفوظة أحدث من الواردة أو مثلها (<see cref="IsNewer"/>).</summary>
    public static bool HasNewerThan(this IExternallyOwned entity, DateTime incomingModifiedUtc) =>
        entity.ExternalId is not null && !IsNewer(entity.SourceModifiedAtUtc, incomingModifiedUtc);
}

/// <summary>أثر تطبيق نسخة واردة من نظام الشركة على كيان نسخة.</summary>
public enum SourceChange
{
    Unchanged,
    Updated,
    Deactivated,
    Reactivated,
}
