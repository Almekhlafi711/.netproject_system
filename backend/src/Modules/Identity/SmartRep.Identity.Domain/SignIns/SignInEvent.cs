using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Identity.Domain.SignIns;

/// <summary>نتيجة محاولة الدخول كما وصلت لصاحبها (UC-01: الخطوة 5 واستثناءاتها).</summary>
public enum SignInOutcome
{
    /// <summary>دخل وصدرت له جلسة.</summary>
    Succeeded,

    /// <summary>كلمة المرور خاطئة لحساب موجود.</summary>
    InvalidPassword,

    /// <summary>لا حساب بهذا الاسم؛ والرد له مطابق لكلمة المرور الخاطئة فلا يكشف وجود الحسابات.</summary>
    UnknownUser,

    /// <summary>الحساب مقفل لتكرار المحاولات الفاشلة، أو أقفلته هذه المحاولة.</summary>
    LockedOut,

    /// <summary>كلمة المرور صحيحة والحساب موقوف.</summary>
    AccountDisabled,

    /// <summary>الجهاز محظور.</summary>
    DeviceBlocked,

    /// <summary>جهاز جديد أو غير معتمد والسياسة تشترط اعتماده.</summary>
    DevicePendingApproval,
}

/// <summary>
/// محاولة دخول واحدة بنتيجتها (UC-01، القرار D1.1): بأي اسم، ولأي حساب إن وُجد، ومن أي عنوان وجهاز، ومتى. للإضافة فقط:
/// لا تُعدَّل بعد كتابتها، وتمر آلياً بسجل التدقيق (Ledger)، ولا تُحذف إلا بعد مدة الاحتفاظ. لا تُكتب فيها كلمة المرور ولا
/// جزء منها أبداً.
/// </summary>
public sealed class SignInEvent : Entity, IAuditable
{
    public const int UserNameMaxLength = 256;
    public const int IpAddressMaxLength = 64;
    public const int DeviceIdMaxLength = 100;
    public const int PlatformMaxLength = 20;
    public const int OutcomeMaxLength = 30;

    private SignInEvent(Guid id)
        : base(id)
    {
    }

    private SignInEvent()
    {
    }

    /// <summary>شركة الحساب الذي طابقه الاسم؛ فارغ إن لم يوجد حساب بالاسم.</summary>
    public Guid? CompanyId { get; private set; }

    /// <summary>الحساب الذي طابقه الاسم؛ فارغ إن لم يوجد.</summary>
    public Guid? UserId { get; private set; }

    /// <summary>اسم المستخدم كما أدخله صاحب المحاولة، ولو لم يطابق حساباً.</summary>
    public string UserName { get; private set; } = null!;

    /// <summary>نتيجة المحاولة، إحدى قيم <see cref="SignInOutcome"/>.</summary>
    public SignInOutcome Outcome { get; private set; }

    /// <summary>عنوان IP الذي جاءت منه المحاولة.</summary>
    public string? IpAddress { get; private set; }

    /// <summary>معرّف الجهاز الذي أرسله التطبيق.</summary>
    public string DeviceId { get; private set; } = null!;

    /// <summary>منصة المحاولة: web أو android أو ios.</summary>
    public string Platform { get; private set; } = null!;

    /// <summary>وقت المحاولة (UTC)، يملؤه النظام آلياً عند الحفظ.</summary>
    public DateTime CreatedAtUtc { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTime? ModifiedAtUtc { get; set; }

    public Guid? ModifiedBy { get; set; }

    /// <summary>يسجّل محاولة دخول. أطوال النصوص يضمنها التحقق من طلب الدخول بثوابت هذا الكيان نفسها.</summary>
    public static SignInEvent Record(
        string userName, Guid? userId, Guid? companyId, SignInOutcome outcome, string? ipAddress, string deviceId, string platform) =>
        new(SequentialGuid.New())
        {
            UserName = userName,
            UserId = userId,
            CompanyId = companyId,
            Outcome = outcome,
            IpAddress = ipAddress,
            DeviceId = deviceId,
            Platform = platform,
        };
}
