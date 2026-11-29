using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Domain.Archive;

public enum EditRequestStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
}

/// <summary>
/// طلب تعديل سجل مقفل: المسار الوحيد لتغييره لغير المدير العام.
/// BR-02: لا يراجع المستخدم طلباً قدّمه بنفسه، فيبقى كل تعديل بموافقة شخصين.
/// </summary>
public sealed class ArchiveEditRequest : AggregateRoot
{
    private ArchiveEditRequest(Guid id, Guid recordId, string recordTitle, Actor requester, string reason, string proposedChange, string? proposedTitle, DateTime nowUtc)
        : base(id)
    {
        RecordId = recordId;
        RecordTitle = recordTitle;
        RequestedBy = requester.UserId;
        RequestedByName = requester.Name;
        Reason = reason;
        ProposedChange = proposedChange;
        ProposedTitle = proposedTitle;
        RequestedAtUtc = nowUtc;
        Status = EditRequestStatus.Pending;
    }

    private ArchiveEditRequest()
    {
    }

    public Guid RecordId { get; private set; }

    /// <summary>عنوان المستند وقت الطلب (نسخة للعرض).</summary>
    public string RecordTitle { get; private set; } = null!;

    /// <summary>المستخدم الذي طلب التعديل.</summary>
    public Guid RequestedBy { get; private set; }

    public string RequestedByName { get; private set; } = null!;

    public DateTime RequestedAtUtc { get; private set; }

    public string Reason { get; private set; } = null!;

    /// <summary>التعديل المقترح بصيغة JSON.</summary>
    public string ProposedChange { get; private set; } = null!;

    /// <summary>عنوان جديد مقترح (اختياري)؛ يُطبَّق عند الاعتماد.</summary>
    public string? ProposedTitle { get; private set; }

    public EditRequestStatus Status { get; private set; }

    /// <summary>المستخدم الذي راجع الطلب.</summary>
    public Guid? ReviewedBy { get; private set; }

    public string? ReviewedByName { get; private set; }

    public DateTime? ReviewedAtUtc { get; private set; }

    public string? ReviewNote { get; private set; }

    public static ArchiveEditRequest Submit(ArchiveRecord record, Actor requester, string reason, string proposedChange, string? proposedTitle, DateTime nowUtc) =>
        new(SequentialGuid.New(), record.Id, record.Title, requester, reason.Trim(), proposedChange.Trim(), proposedTitle?.Trim(), nowUtc);

    public Result Review(bool approve, Actor reviewer, string? note, DateTime nowUtc)
    {
        if (Status != EditRequestStatus.Pending)
        {
            return Result.Failure(GovernanceErrors.RequestAlreadyReviewed);
        }

        // BR-02: فصل المهام
        if (reviewer.UserId == RequestedBy)
        {
            return Result.Failure(GovernanceErrors.CannotReviewOwnRequest);
        }

        Status = approve ? EditRequestStatus.Approved : EditRequestStatus.Rejected;
        ReviewedBy = reviewer.UserId;
        ReviewedByName = reviewer.Name;
        ReviewedAtUtc = nowUtc;
        ReviewNote = note?.Trim();
        return Result.Success();
    }

    /// <summary>عند تجاوز المدير العام يُعتبر الطلب المعلق منفذاً عبر التجاوز.</summary>
    public void FulfilledByOverride(Actor actor, DateTime nowUtc)
    {
        if (Status != EditRequestStatus.Pending)
        {
            return;
        }

        Status = EditRequestStatus.Approved;
        ReviewedBy = actor.UserId;
        ReviewedByName = actor.Name;
        ReviewedAtUtc = nowUtc;
        ReviewNote = "نُفِّذ عبر تجاوز المدير العام";
    }
}
