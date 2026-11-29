namespace SmartRep.Integration.Domain.Sync;

/// <summary>
/// حساب نقطة المزامنة: القاعدة الأهم في التكامل، لأن خطأها إما يضيّع سجلات بصمت أو يكررها بلا نهاية.
/// </summary>
public static class SyncWatermark
{
    /// <summary>
    /// نافذة التداخل: كل تشغيل يعيد قراءة آخر 5 دقائق قبل نقطة المزامنة. السبب أن نظام الشركة قد يحفظ سجلاً بوقت تعديل
    /// أقدم من سجل حُفظ قبله (معاملة طويلة)، فيفوت لو طلبنا ما بعد النقطة بالضبط. إعادة القراءة آمنة لأن التطبيق آمن
    /// للتكرار ويتجاهل النسخ غير الأحدث.
    /// </summary>
    public static readonly TimeSpan Overlap = TimeSpan.FromMinutes(5);

    /// <summary>من أين يبدأ الطلب: النقطة ناقص نافذة التداخل، أو من البداية إن لم تُزامَن بعد.</summary>
    public static DateTime? Since(DateTime? watermarkUtc) => watermarkUtc is { } w ? w - Overlap : null;

    /// <summary>
    /// النقطة الجديدة بعد تشغيل ناجح:
    ///  - أحدث وقت تعديل طُبِّق، ولا تعود النقطة إلى الوراء أبداً.
    ///  - إن فشل تطبيق سجلات: لا تتجاوز أقدمها، فتُطلب من جديد في التشغيل التالي حتى تنجح (مثل عميل وصل قبل فرعه).
    /// </summary>
    /// <param name="currentUtc">النقطة قبل التشغيل.</param>
    /// <param name="maxAppliedUtc">أحدث وقت تعديل بين السجلات المستلمة (فارغ إن لم يصل شيء).</param>
    /// <param name="minFailedUtc">أقدم وقت تعديل بين السجلات التي فشل تطبيقها (فارغ إن لم يفشل شيء).</param>
    public static DateTime? Next(DateTime? currentUtc, DateTime? maxAppliedUtc, DateTime? minFailedUtc)
    {
        var next = Max(currentUtc, maxAppliedUtc);
        if (minFailedUtc is { } failed)
        {
            // أقدم من السجل الفاشل بلحظة واحدة؛ ولا تقل عن النقطة السابقة (السجل الفاشل كان بعدها حتماً)
            var beforeFailed = failed.AddTicks(-1);
            next = currentUtc is { } current && beforeFailed < current ? current : Min(next, beforeFailed);
        }

        return next;
    }

    private static DateTime? Max(DateTime? a, DateTime? b) => a is null ? b : b is null ? a : a > b ? a : b;

    private static DateTime? Min(DateTime? a, DateTime b) => a is { } value && value < b ? value : b;
}
