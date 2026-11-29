namespace SmartRep.Infrastructure.Common.Persistence.Outbox;

/// <summary>
/// رسالة في صندوق الصادر (Outbox Pattern).
///
/// المشكلة التي يحلها: عند ترحيل فاتورة نريد أيضاً احتساب ربحيتها وإرسال إنذار إن كانت خاسرة.
/// لو نفّذنا ذلك في نفس الطلب لتأخر رد المندوب (يخالف NFR-02)، ولو أرسلناه بعد الحفظ مباشرة
/// ثم انقطع الخادم لضاع الحدث.
///
/// الحل: نحفظ الحدث كسطر في هذا الجدول داخل نفس معاملة الفاتورة (فإما يُحفظان معاً أو لا شيء)،
/// ثم تلتقطه خدمة خلفية وتعالجه، وتعيد المحاولة إن فشل.
/// </summary>
public sealed class OutboxMessage
{
    public Guid Id { get; init; }

    /// <summary>اسم نوع الحدث الكامل لإعادة بنائه عند المعالجة.</summary>
    public required string Type { get; init; }

    /// <summary>محتوى الحدث بصيغة JSON.</summary>
    public required string Content { get; init; }

    public DateTime OccurredOnUtc { get; init; }

    public DateTime? ProcessedOnUtc { get; set; }

    public int Attempts { get; set; }

    public string? Error { get; set; }
}
