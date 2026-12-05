using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Notifications.Domain.Alerts;

/// <summary>
/// إشعار حدث لمستخدم واحد (FR-39): طلب اعتماد ينتظره، قرار على طلبه، تصعيد، فرق إغلاق...
/// يحمل رابط الشاشة المعنية فيفتحها المستخدم بنقرة من الجرس. لا يُعدَّل إلا بتعليمه مقروءاً.
/// </summary>
[NotAudited("تسليم الإشعارات وقراءتها، لا سجل تجاري")]
public sealed class UserNotification : Entity
{
    private UserNotification(Guid id)
        : base(id)
    {
    }

    private UserNotification()
    {
    }

    public Guid UserId { get; private set; }

    public string Kind { get; private set; } = null!;

    public string Title { get; private set; } = null!;

    public string Body { get; private set; } = null!;

    /// <summary>Info / Success / Warning / Critical.</summary>
    public string Level { get; private set; } = null!;

    /// <summary>مفتاح الشاشة التي يفتحها الإشعار عند النقر.</summary>
    public string? Screen { get; private set; }

    /// <summary>معاملات الشاشة بصيغة JSON (مثل معرّف المستند).</summary>
    public string? ParamsJson { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    /// <summary>وقت القراءة (UTC)؛ فارغ يعني غير مقروء.</summary>
    public DateTime? ReadAtUtc { get; private set; }

    public static UserNotification Create(Guid userId, string kind, string title, string body, string level, string? screen, string? paramsJson, DateTime nowUtc) =>
        new(SequentialGuid.New())
        {
            UserId = userId,
            Kind = kind,
            Title = title.Length > 200 ? title[..200] : title,
            Body = body.Length > 1000 ? body[..1000] : body,
            Level = level,
            Screen = screen,
            ParamsJson = paramsJson,
            CreatedAtUtc = nowUtc,
        };

    public void MarkRead(DateTime nowUtc) => ReadAtUtc ??= nowUtc;
}
