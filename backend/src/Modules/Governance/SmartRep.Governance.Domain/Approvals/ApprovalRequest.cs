using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Domain.Approvals;

public enum ApprovalStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Returned = 3,
    Cancelled = 4,
}

public enum ApprovalAction
{
    Submitted = 0,
    Approved = 1,
    Rejected = 2,
    Returned = 3,
    Escalated = 4,
    Cancelled = 5,
}

/// <summary>
/// مستويات الاعتماد الثلاثة (UC-21): المشرف الميداني لفريقه، ثم مدير المبيعات لفرعه، ثم الإدارة العليا
/// (المدير المالي أو المدير العام) للشركة. المستوى المطلوب يحدده مبلغ الطلب وفق حدود السياسات (FR-40).
/// </summary>
public static class ApprovalLevels
{
    public const int Supervisor = 1;
    public const int SalesManager = 2;
    public const int Executive = 3;

    public static string Name(int level) => level switch
    {
        Supervisor => "المشرف الميداني",
        SalesManager => "مدير المبيعات",
        _ => "الإدارة العليا",
    };

    /// <summary>المستوى بحسب المبلغ: حتى الحد الأول للمشرف، وحتى الثاني لمدير المبيعات، وما فوقه للإدارة.</summary>
    public static int ForAmount(decimal amount, decimal level1Max, decimal level2Max) =>
        amount <= level1Max ? Supervisor : amount <= level2Max ? SalesManager : Executive;
}

/// <summary>من يقرر: المستخدم ومستواه الأعلى بين أدواره.</summary>
public sealed record Approver(Guid Id, string Name, int Level);

/// <summary>
/// طلب الاعتماد (FR-38): يمر بالمستويات تصاعدياً حتى يبلغ المستوى المطلوب، أو يُرفض/يُعاد في أي مستوى.
/// - لا يقرر المنشئ في طلبه (BR-02)، ولا يقرر إلا من مستواه ≥ المستوى الحالي.
/// - قرار من مستوى أعلى يكفي عمّا دونه (مدير المبيعات يعتمد طلب مستوى المشرف مباشرة).
/// - إن لم يُتخذ قرار قبل المهلة يُصعَّد آلياً للمستوى الأعلى، ويُسجَّل كل ذلك في سجل خطوات لا يُعدَّل.
/// </summary>
public sealed class ApprovalRequest : AuditableAggregateRoot
{
    private readonly List<ApprovalStep> _steps = [];

    private ApprovalRequest(Guid id)
        : base(id)
    {
    }

    private ApprovalRequest()
    {
    }

    public string Type { get; private set; } = null!;

    public Guid SourceId { get; private set; }

    public string Title { get; private set; } = null!;

    public string? Reference { get; private set; }

    public string Reason { get; private set; } = null!;

    /// <summary>المبلغ الذي تحدد به درجة الاعتماد (تجاوز الحد، قيمة الخصم، الفرق، قيمة المصروف...).</summary>
    public decimal Amount { get; private set; }

    /// <summary>قيمة المستند كاملاً (للعرض).</summary>
    public decimal DocumentValue { get; private set; }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TeamId { get; private set; }

    /// <summary>المستخدم الذي قدّم الطلب.</summary>
    public Guid RequestedById { get; private set; }

    /// <summary>انتقل منشئ الطلب لفريق آخر وطلبه معلّق: يُحال لمشرف فريقه الجديد.</summary>
    public bool FollowRequesterTeam(Guid? teamId)
    {
        if (Status != ApprovalStatus.Pending || TeamId == teamId)
        {
            return false;
        }

        TeamId = teamId;
        return true;
    }

    public string RequestedByName { get; private set; } = null!;

    public DateTime RequestedAtUtc { get; private set; }

    /// <summary>المستوى الإداري المطلوب لاعتماد الطلب (1 مشرف حتى 4 إدارة عليا).</summary>
    public int RequiredLevel { get; private set; }

    /// <summary>المستوى الذي ينتظر قراره الطلب الآن.</summary>
    public int CurrentLevel { get; private set; }

    public ApprovalStatus Status { get; private set; }

    /// <summary>مهلة القرار في المستوى الحالي؛ بعدها يُصعَّد آلياً.</summary>
    public DateTime DueAtUtc { get; private set; }

    /// <summary>عدد مرات تصعيد الطلب لتجاوزه مهلة القرار.</summary>
    public int EscalationCount { get; private set; }

    public DateTime? DecidedAtUtc { get; private set; }

    public string? DecidedByName { get; private set; }

    public string? DecisionNote { get; private set; }

    public IReadOnlyCollection<ApprovalStep> Steps => _steps.AsReadOnly();

    public static ApprovalRequest Submit(
        string type, Guid sourceId, string title, string? reference, string reason, decimal amount, decimal documentValue,
        Guid companyId, Guid branchId, Guid? teamId, Guid requestedById, string requestedByName,
        int requiredLevel, int startLevel, DateTime nowUtc, TimeSpan decisionWindow)
    {
        var request = new ApprovalRequest(SequentialGuid.New())
        {
            Type = type,
            SourceId = sourceId,
            Title = title,
            Reference = reference,
            Reason = reason,
            Amount = amount,
            DocumentValue = documentValue,
            CompanyId = companyId,
            BranchId = branchId,
            TeamId = teamId,
            RequestedById = requestedById,
            RequestedByName = requestedByName,
            RequestedAtUtc = nowUtc,
            CurrentLevel = Math.Clamp(startLevel, ApprovalLevels.Supervisor, ApprovalLevels.Executive),
            Status = ApprovalStatus.Pending,
            DueAtUtc = nowUtc + decisionWindow,
        };

        // المنشئ لا يعتمد طلبه: إن كان هو نفسه في مستوى المطلوب، يبدأ الطلب من المستوى الذي فوقه
        request.RequiredLevel = Math.Clamp(Math.Max(requiredLevel, request.CurrentLevel), ApprovalLevels.Supervisor, ApprovalLevels.Executive);
        request.AddStep(ApprovalAction.Submitted, request.CurrentLevel, requestedById, requestedByName, reason, nowUtc);
        return request;
    }

    /// <summary>قرار معتمِد. يعيد ما إذا كان القرار نهائياً (يجب تنفيذ أثره) أم أُحيل للمستوى التالي.</summary>
    public Result<bool> Decide(Approver approver, Decision decision, string? note, DateTime nowUtc, TimeSpan decisionWindow)
    {
        if (Status != ApprovalStatus.Pending)
        {
            return GovernanceErrors.ApprovalClosed;
        }

        if (approver.Id == RequestedById)
        {
            return GovernanceErrors.ApprovalSelfDecision;
        }

        if (approver.Level < CurrentLevel)
        {
            return GovernanceErrors.ApprovalLevelTooLow(ApprovalLevels.Name(CurrentLevel));
        }

        if (decision != Decision.Approve && string.IsNullOrWhiteSpace(note))
        {
            return GovernanceErrors.ApprovalNoteRequired;
        }

        var cleanNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        switch (decision)
        {
            case Decision.Reject:
                Close(ApprovalStatus.Rejected, ApprovalAction.Rejected, approver, cleanNote, nowUtc);
                return true;
            case Decision.Return:
                Close(ApprovalStatus.Returned, ApprovalAction.Returned, approver, cleanNote, nowUtc);
                return true;
        }

        if (approver.Level >= RequiredLevel)
        {
            Close(ApprovalStatus.Approved, ApprovalAction.Approved, approver, cleanNote, nowUtc);
            return true;
        }

        // اعتماد جزئي: يُحال للمستوى الذي فوق المعتمِد، بمهلة جديدة
        AddStep(ApprovalAction.Approved, approver.Level, approver.Id, approver.Name, cleanNote, nowUtc);
        CurrentLevel = approver.Level + 1;
        DueAtUtc = nowUtc + decisionWindow;
        return false;
    }

    /// <summary>التصعيد الآلي عند انتهاء المهلة (يستدعيه المجدول): للمستوى الأعلى، أو تجديد المهلة في الأعلى.</summary>
    public bool EscalateIfOverdue(DateTime nowUtc, TimeSpan decisionWindow)
    {
        if (Status != ApprovalStatus.Pending || nowUtc < DueAtUtc)
        {
            return false;
        }

        var from = CurrentLevel;
        CurrentLevel = Math.Min(ApprovalLevels.Executive, CurrentLevel + 1);
        RequiredLevel = Math.Max(RequiredLevel, CurrentLevel);
        EscalationCount++;
        DueAtUtc = nowUtc + decisionWindow;
        AddStep(
            ApprovalAction.Escalated, CurrentLevel, null, "النظام",
            from == CurrentLevel ? "تجاوز المهلة مجدداً في أعلى مستوى" : $"تجاوز المهلة لدى {ApprovalLevels.Name(from)}", nowUtc);
        return true;
    }

    public Result Cancel(Guid byId, string byName, DateTime nowUtc)
    {
        if (Status != ApprovalStatus.Pending)
        {
            return Result.Failure(GovernanceErrors.ApprovalClosed);
        }

        Status = ApprovalStatus.Cancelled;
        DecidedAtUtc = nowUtc;
        AddStep(ApprovalAction.Cancelled, CurrentLevel, byId, byName, null, nowUtc);
        return Result.Success();
    }

    private void Close(ApprovalStatus status, ApprovalAction action, Approver approver, string? note, DateTime nowUtc)
    {
        Status = status;
        DecidedAtUtc = nowUtc;
        DecidedByName = approver.Name;
        DecisionNote = note;
        AddStep(action, approver.Level, approver.Id, approver.Name, note, nowUtc);
    }

    private void AddStep(ApprovalAction action, int level, Guid? actorId, string actorName, string? note, DateTime nowUtc) =>
        _steps.Add(new ApprovalStep(SequentialGuid.New(), Id, action, level, actorId, actorName, note, nowUtc));
}

/// <summary>قرار المعتمِد كما يصل للنطاق.</summary>
public enum Decision
{
    Approve = 0,
    Reject = 1,
    Return = 2,
}

/// <summary>خطوة في سجل الطلب (تقديم، اعتماد، رفض، إعادة، تصعيد، إلغاء) — إضافة فقط.</summary>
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
