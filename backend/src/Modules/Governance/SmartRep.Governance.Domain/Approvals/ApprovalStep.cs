using SmartRep.SharedKernel.Domain;

namespace SmartRep.Governance.Domain.Approvals;

/// <summary>خطوة في سجل الطلب (تقديم، اعتماد، رفض، إعادة، تصعيد، إلغاء، تنفيذ الأثر أو تعذّره) — إضافة فقط.</summary>
public sealed class ApprovalStep : Entity
{
    internal ApprovalStep(Guid id, Guid requestId, ApprovalAction action, int level, Guid? actorId, string actorName, string? note, DateTime atUtc)
        : base(id)
    {
        RequestId = requestId;
        Action = action;
        Level = level;
        ActorId = actorId;
        ActorName = actorName;
        Note = note;
        AtUtc = atUtc;
    }

    private ApprovalStep()
    {
    }

    public Guid RequestId { get; private set; }

    public ApprovalAction Action { get; private set; }

    /// <summary>المستوى الإداري للخطوة.</summary>
    public int Level { get; private set; }

    /// <summary>المستخدم صاحب الخطوة (فارغ للتصعيد الآلي).</summary>
    public Guid? ActorId { get; private set; }

    /// <summary>اسم صاحب الخطوة.</summary>
    public string ActorName { get; private set; } = null!;

    /// <summary>ملاحظة الخطوة.</summary>
    public string? Note { get; private set; }

    public DateTime AtUtc { get; private set; }
}
