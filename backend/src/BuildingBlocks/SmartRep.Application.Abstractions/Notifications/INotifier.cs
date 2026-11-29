namespace SmartRep.Application.Abstractions.Notifications;

/// <summary>درجة الإشعار (تحدد لونه وصوته في الواجهة).</summary>
public enum NotificationLevel
{
    Info = 0,
    Success = 1,
    Warning = 2,
    Critical = 3,
}

/// <summary>
/// إشعار حدث لمستخدم (FR-39): عنوان ونص، ورابط للشاشة المعنية (مفتاح الشاشة ومعاملاتها) فيفتحها بنقرة.
/// </summary>
public sealed record NotificationMessage(
    string Kind,
    string Title,
    string Body,
    NotificationLevel Level,
    string? Screen = null,
    IReadOnlyDictionary<string, string>? Params = null);

/// <summary>
/// خدمة الإشعارات (UC-25): تحفظ الإشعار لكل مستلم وتدفعه لحظياً لمن هو متصل. تنفّذها وحدة الإشعارات.
/// فشل الدفع اللحظي لا يُفشل العملية الأصلية: الإشعار محفوظ ويظهر عند فتح الجرس.
/// </summary>
public interface INotifier
{
    Task NotifyAsync(IReadOnlyCollection<Guid> userIds, NotificationMessage message, CancellationToken cancellationToken);
}

/// <summary>
/// إشارة لحظية «تغيّرت صلاحياتك أو نطاقك»: تُرسل لمتصفح المستخدم المفتوح فيجدد جلسته فوراً،
/// فتظهر الشاشات الجديدة وتختفي المسحوبة دون انتظار انتهاء التوكن أو إعادة الدخول.
/// الخادم لا يعتمد عليها للأمان (التوكن القديم يُرفض أصلاً بتغيير البصمة)، بل لتحديث الواجهة.
/// </summary>
public interface ISessionSignal
{
    Task SessionChangedAsync(IReadOnlyCollection<Guid> userIds, string reason, CancellationToken cancellationToken);
}
