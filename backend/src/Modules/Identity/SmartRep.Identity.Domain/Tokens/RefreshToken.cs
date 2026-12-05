using SmartRep.SharedKernel.Domain;

namespace SmartRep.Identity.Domain.Tokens;

/// <summary>
/// توكن التجديد (Refresh Token): يسمح بالحصول على توكن وصول جديد دون إعادة إدخال كلمة المرور.
///
/// إجراءات الحماية المطبّقة (توصيات OAuth 2.0 Security BCP):
///  1) لا نخزّن التوكن نفسه، بل تجزئته SHA-256 فقط. لو سُرقت القاعدة لا يمكن استخدام ما فيها.
///  2) التدوير (Rotation): كل استخدام يُبطل التوكن ويصدر بديلاً جديداً.
///  3) كشف إعادة الاستخدام: لو استُخدم توكن مُبطَل (أي أن نسخة منه سُرقت)، نُبطل «العائلة» كلها
///     فيخرج المهاجم والمستخدم معاً، ويضطر المستخدم الحقيقي للدخول من جديد.
///  4) الربط بالجهاز: التوكن صالح فقط من الجهاز الذي صدر له.
/// </summary>
[NotAudited("سر الجلسة (تجزئة رمز التجديد)، وفتح الجلسات وإغلاقها مسجل في أحداث الدخول (F1.5)")]
public sealed class RefreshToken
{
    public Guid Id { get; init; }

    public Guid UserId { get; init; }

    /// <summary>تجزئة SHA-256 للتوكن بصيغة Base64.</summary>
    public required string TokenHash { get; init; }

    /// <summary>كل التوكنات الناتجة عن نفس تسجيل الدخول تشترك في عائلة واحدة.</summary>
    public Guid FamilyId { get; init; }

    /// <summary>معرّف الجهاز الذي صدر له التوكن.</summary>
    public required string DeviceId { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime ExpiresAtUtc { get; init; }

    /// <summary>عنوان IP عند الإصدار.</summary>
    public string? CreatedByIp { get; init; }

    /// <summary>وقت إبطال التوكن (UTC).</summary>
    public DateTime? RevokedAtUtc { get; private set; }

    /// <summary>سبب الإبطال (خروج، تدوير، اشتباه سرقة).</summary>
    public string? RevokedReason { get; private set; }

    /// <summary>التوكن الذي حل محله عند التدوير؛ إعادة استخدام توكن مُستبدل تُبطل العائلة كلها.</summary>
    public Guid? ReplacedByTokenId { get; private set; }

    public bool IsRevoked => RevokedAtUtc is not null;

    public bool IsExpired(DateTime nowUtc) => nowUtc >= ExpiresAtUtc;

    public void Revoke(DateTime nowUtc, string reason, Guid? replacedBy = null)
    {
        if (IsRevoked)
        {
            return;
        }

        RevokedAtUtc = nowUtc;
        RevokedReason = reason;
        ReplacedByTokenId = replacedBy;
    }
}
