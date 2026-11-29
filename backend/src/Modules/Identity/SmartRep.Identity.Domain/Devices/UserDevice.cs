using SmartRep.SharedKernel.Domain;

namespace SmartRep.Identity.Domain.Devices;

/// <summary>
/// جهاز مسجّل للمستخدم (FR-34: «التحقق من حالة الحساب والجهاز المسجل»).
/// يُسجَّل تلقائياً عند أول دخول. يمكن للمسؤول حظره (مثلاً عند فقدان الهاتف)، فيُرفض أي دخول
/// أو تجديد منه فوراً. وتسمح سياسة قابلة للتهيئة باشتراط اعتماد جهاز المندوب قبل استخدامه.
/// </summary>
public sealed class UserDevice : IAuditable
{
    public Guid Id { get; init; }

    public Guid UserId { get; init; }

    /// <summary>معرّف ثابت يولّده التطبيق عند تثبيته ويحفظه في التخزين الآمن للهاتف.</summary>
    public required string DeviceId { get; init; }

    /// <summary>اسم الجهاز كما أبلغ عنه التطبيق.</summary>
    public string? DeviceName { get; set; }

    /// <summary>web / android / ios.</summary>
    public required string Platform { get; set; }

    /// <summary>هل اعتمد المسؤول الجهاز؟</summary>
    public bool IsApproved { get; set; }

    /// <summary>جهاز محظور: يُرفض الدخول منه.</summary>
    public bool IsBlocked { get; set; }

    /// <summary>أول دخول من الجهاز (UTC).</summary>
    public DateTime FirstSeenUtc { get; init; }

    /// <summary>آخر دخول من الجهاز (UTC).</summary>
    public DateTime LastSeenUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTime? ModifiedAtUtc { get; set; }

    public Guid? ModifiedBy { get; set; }
}
