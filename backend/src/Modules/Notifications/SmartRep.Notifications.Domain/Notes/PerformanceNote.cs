using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Notifications.Domain.Notes;

/// <summary>نوع الملاحظة: إشادة، أو توجيه للتحسين، أو تنبيه رسمي.</summary>
public enum NoteKind
{
    Praise = 0,
    Coaching = 1,
    Warning = 2,
}

/// <summary>محور الملاحظة: ما الذي تخصه من أداء المندوب.</summary>
public enum NoteTopic
{
    Sales = 0,

    /// <summary>مزيج المنتجات والأصناف (ومنه ما يكشفه FR-28).</summary>
    Mix = 1,
    Collection = 2,
    Visits = 3,
    Discipline = 4,
    Profitability = 5,
    Other = 6,
}

public enum NoteStatus
{
    /// <summary>بانتظار اطلاع المندوب.</summary>
    Open = 0,

    /// <summary>اطلع عليها المندوب (وربما ردّ).</summary>
    Acknowledged = 1,

    /// <summary>أغلقها المشرف بعد المتابعة.</summary>
    Resolved = 2,
}

/// <summary>
/// ملاحظة أداء من المشرف (أو مدير المبيعات) على مندوب في نطاقه (FR-39 / UC-29): نوعها ومحورها ونصها، ومرجع
/// اختياري لما بُنيت عليه (تقرير، شهر هدف، مستند)، وموعد متابعة. دورتها: مفتوحة ← اطلع عليها المندوب وردّ ←
/// أغلقها المشرف بنتيجة المتابعة. لا تُعدَّل بعد كتابتها ولا تُحذف، فتبقى سجلاً منصفاً للطرفين.
/// </summary>
public sealed class PerformanceNote : AggregateRoot
{
    public const int MaxBody = 2000;
    public const int MaxReply = 1000;

    private PerformanceNote(Guid id)
        : base(id)
    {
    }

    private PerformanceNote()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    /// <summary>فريق المندوب الحالي (ينتقل معه إن نُقل فيرى مشرفه الجديد سجله).</summary>
    public Guid? TeamId { get; private set; }

    public Guid RepId { get; private set; }

    public string RepName { get; private set; } = null!;

    /// <summary>المشرف أو المدير كاتب الملاحظة.</summary>
    public Guid AuthorId { get; private set; }

    /// <summary>اسم الكاتب.</summary>
    public string AuthorName { get; private set; } = null!;

    public NoteKind Kind { get; private set; }

    /// <summary>موضوع الملاحظة.</summary>
    public NoteTopic Topic { get; private set; }

    public string Body { get; private set; } = null!;

    /// <summary>ما بُنيت عليه الملاحظة (مثل «كشف الأهداف 2026-09» أو رقم فاتورة).</summary>
    public string? Reference { get; private set; }

    /// <summary>موعد المتابعة؛ تجاوزه دون إغلاق يظهر في التنبيهات.</summary>
    public DateOnly? FollowUpOn { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime? AcknowledgedAtUtc { get; private set; }

    /// <summary>رد المندوب على الملاحظة.</summary>
    public string? RepReply { get; private set; }

    /// <summary>وقت إغلاق الملاحظة (UTC).</summary>
    public DateTime? ResolvedAtUtc { get; private set; }

    /// <summary>اسم من أغلقها.</summary>
    public string? ResolvedByName { get; private set; }

    /// <summary>نتيجة المتابعة عند الإغلاق.</summary>
    public string? Outcome { get; private set; }

    public NoteStatus Status => ResolvedAtUtc is not null ? NoteStatus.Resolved : AcknowledgedAtUtc is not null ? NoteStatus.Acknowledged : NoteStatus.Open;

    public bool IsOverdue(DateOnly today) => ResolvedAtUtc is null && FollowUpOn is { } due && due < today;

    public static Result<PerformanceNote> Create(
        Guid companyId, Guid branchId, Guid? teamId, (Guid Id, string Name) rep, (Guid Id, string Name) author,
        NoteKind kind, NoteTopic topic, string body, string? reference, DateOnly? followUpOn, DateTime nowUtc)
    {
        if (rep.Id == author.Id)
        {
            return NotificationsErrors.NoteToSelf;
        }

        var text = body?.Trim() ?? string.Empty;
        if (text.Length == 0 || text.Length > MaxBody || !Enum.IsDefined(kind) || !Enum.IsDefined(topic))
        {
            return NotificationsErrors.InvalidNote;
        }

        if (followUpOn is { } due && due < DateOnly.FromDateTime(nowUtc))
        {
            return NotificationsErrors.InvalidFollowUp;
        }

        return new PerformanceNote(SequentialGuid.New())
        {
            CompanyId = companyId,
            BranchId = branchId,
            TeamId = teamId,
            RepId = rep.Id,
            RepName = rep.Name,
            AuthorId = author.Id,
            AuthorName = author.Name,
            Kind = kind,
            Topic = topic,
            Body = text,
            Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim()[..Math.Min(reference.Trim().Length, 200)],
            FollowUpOn = followUpOn,
            CreatedAtUtc = nowUtc,
        };
    }

    /// <summary>اطلاع المندوب وردّه (مرة واحدة): وحده صاحب الملاحظة يطّلع عليها.</summary>
    public Result Acknowledge(Guid userId, string? reply, DateTime nowUtc)
    {
        if (userId != RepId)
        {
            return Result.Failure(NotificationsErrors.NotNoteRecipient);
        }

        if (AcknowledgedAtUtc is not null)
        {
            return Result.Failure(NotificationsErrors.NoteAlreadyAcknowledged);
        }

        var text = reply?.Trim();
        if (text is { Length: > MaxReply })
        {
            return Result.Failure(NotificationsErrors.InvalidNote);
        }

        AcknowledgedAtUtc = nowUtc;
        RepReply = string.IsNullOrEmpty(text) ? null : text;
        return Result.Success();
    }

    /// <summary>إغلاق المتابعة بنتيجتها؛ لا يُغلقها المندوب نفسه.</summary>
    public Result Resolve(Guid userId, string userName, string? outcome, DateTime nowUtc)
    {
        if (userId == RepId)
        {
            return Result.Failure(NotificationsErrors.RepCannotResolve);
        }

        if (ResolvedAtUtc is not null)
        {
            return Result.Failure(NotificationsErrors.NoteAlreadyResolved);
        }

        var text = outcome?.Trim();
        if (text is { Length: > MaxReply })
        {
            return Result.Failure(NotificationsErrors.InvalidNote);
        }

        ResolvedAtUtc = nowUtc;
        ResolvedByName = userName;
        Outcome = string.IsNullOrEmpty(text) ? null : text;
        return Result.Success();
    }

    /// <summary>نُقل المندوب لفريق آخر: سجله ينتقل معه.</summary>
    public void MoveToTeam(Guid? teamId) => TeamId = teamId;
}
