using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Domain.Archive;

/// <summary>
/// نسخة من السجل: لقطة غير قابلة للتعديل. الجدول في القاعدة من نوع Ledger للإضافة فقط،
/// فلا يمكن تعديل أي نسخة أو حذفها حتى من مدير القاعدة.
/// </summary>
[NotAudited("نسخ السجل المؤرشف هي تاريخه نفسه: جدول Ledger للإضافة فقط لا يُعدَّل ولا يُحذف")]
public sealed class ArchiveVersion
{
    internal ArchiveVersion(Guid recordId, int version, string title, ArchiveStatus status, string reason, Actor actor, DateTime atUtc, bool isOverride)
    {
        Id = SequentialGuid.New();
        RecordId = recordId;
        Version = version;
        Title = title;
        Status = status;
        Reason = reason;
        ByUserId = actor.UserId;
        ByName = actor.Name;
        AtUtc = atUtc;
        IsOverride = isOverride;
    }

    private ArchiveVersion()
    {
    }

    public Guid Id { get; private set; }

    public Guid RecordId { get; private set; }

    /// <summary>رقم النسخة متسلسلاً من 1.</summary>
    public int Version { get; private set; }

    public string Title { get; private set; } = null!;

    public ArchiveStatus Status { get; private set; }

    public string Reason { get; private set; } = null!;

    /// <summary>المستخدم الذي أنشأ النسخة.</summary>
    public Guid ByUserId { get; private set; }

    /// <summary>اسم منشئ النسخة.</summary>
    public string ByName { get; private set; } = null!;

    public DateTime AtUtc { get; private set; }

    /// <summary>نسخة بتجاوز إداري دون مسار طلب التعديل.</summary>
    public bool IsOverride { get; private set; }
}
