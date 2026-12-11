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

    /// <summary>نُفِّذ أثر القرار في الوحدة صاحبة المستند.</summary>
    Executed = 6,

    /// <summary>تعذّر تنفيذ أثر القرار، والسبب في ملاحظة الخطوة.</summary>
    ExecutionFailed = 7,
}

/// <summary>
/// تنفيذ أثر القرار النهائي (الحالة 3.8.3): الاعتماد قرار والتنفيذ أثر يليه. None ما دام الطلب لم يُحسم أو أُلغي؛ Pending
/// حُسم والأثر يُنفَّذ في الخلفية؛ ثم Executed أو Failed بسببه.
/// </summary>
public enum ApprovalExecution
{
    None = 0,
    Pending = 1,
    Executed = 2,
    Failed = 3,
}

/// <summary>قرار المعتمِد كما يصل للنطاق.</summary>
public enum Decision
{
    Approve = 0,
    Reject = 1,
    Return = 2,
}

/// <summary>
/// طلب الاعتماد (FR-38): يمر بالمستويات تصاعدياً حتى يبلغ المستوى المطلوب، أو يُرفض/يُعاد في أي مستوى.
/// - لا يقرر المنشئ في طلبه (BR-02)، ولا يقرر إلا من مستواه ≥ المستوى الحالي.
/// - قرار من مستوى أعلى يكفي عمّا دونه (مدير المبيعات يعتمد طلب مستوى المشرف مباشرة).
/// - إن لم يُتخذ قرار قبل المهلة يُصعَّد آلياً للمستوى الأعلى، ويُسجَّل كل ذلك في سجل خطوات لا يُعدَّل.
/// </summary>
public sealed class ApprovalRequest : AuditableAggregateRoot
{
    /// <summary>أقصى طول لملاحظة القرار أو الخطوة أو سبب التعذر.</summary>
    public const int MaxNoteLength = 500;

    private readonly List<ApprovalStep> _steps = [];
    private readonly List<ApprovalParty> _parties = [];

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

    /// <summary>حالة تنفيذ أثر القرار النهائي في الوحدة صاحبة المستند.</summary>
    public ApprovalExecution Execution { get; private set; }

    /// <summary>سبب تعذّر التنفيذ كما بلّغت به الوحدة (نقص مخزون، مستند أُلغي...).</summary>
    public string? ExecutionError { get; private set; }

    /// <summary>وقت معرفة نتيجة التنفيذ، نُفِّذ أو تعذّر.</summary>
    public DateTime? ExecutedAtUtc { get; private set; }

    public IReadOnlyCollection<ApprovalStep> Steps => _steps.AsReadOnly();

    /// <summary>أطراف الواقعة غير المنشئ (D5.8): لا يقررون فيها. المنشئ طرف دائماً ولا يُخزَّن هنا.</summary>
    public IReadOnlyCollection<ApprovalParty> Parties => _parties.AsReadOnly();

    /// <summary>هل المستخدم طرف في الواقعة (المنشئ أو من سمّاه المستند)؟ الطرف لا يقرر فيها.</summary>
    public bool IsParty(Guid userId) => userId == RequestedById || _parties.Any(p => p.UserId == userId);

    /// <summary>
    /// يفتح الطلب. <paramref name="id"/> معرّف حدث طلب المستند (F2.2b): فالحدث إن أُعيد لا يفتح طلباً ثانياً، والقاعدة
    /// تضمن ذلك بالمفتاح الأساسي حتى لو عولج الحدث مرتين معاً.
    /// </summary>
    public static ApprovalRequest Submit(
        Guid id, string type, Guid sourceId, string title, string? reference, string reason, decimal amount, decimal documentValue,
        Guid companyId, Guid branchId, Guid? teamId, Guid requestedById, string requestedByName,
        int requiredLevel, int startLevel, DateTime nowUtc, TimeSpan decisionWindow, IReadOnlyCollection<Guid>? parties = null)
    {
        var request = new ApprovalRequest(id)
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
        foreach (var party in (parties ?? []).Where(p => p != Guid.Empty && p != requestedById).Distinct())
        {
            request._parties.Add(new ApprovalParty(id, party));
        }

        request.AddStep(ApprovalAction.Submitted, request.CurrentLevel, requestedById, requestedByName, reason, nowUtc);
        return request;
    }

    /// <summary>
    /// قرار معتمِد. يعيد ما إذا كان القرار نهائياً أم أُحيل للمستوى التالي. النهائي يرفع <see cref="ApprovalDecidedEvent"/>،
    /// فيُحفظ مع القرار في معاملة واحدة (الـ Outbox)، ومنه يُنفَّذ الأثر بعده.
    /// </summary>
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

        if (IsParty(approver.Id))
        {
            return GovernanceErrors.ApprovalPartyDecision;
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
                Close(decision, ApprovalStatus.Rejected, ApprovalAction.Rejected, approver, cleanNote, nowUtc);
                return true;
            case Decision.Return:
                Close(decision, ApprovalStatus.Returned, ApprovalAction.Returned, approver, cleanNote, nowUtc);
                return true;
        }

        if (approver.Level >= RequiredLevel)
        {
            Close(decision, ApprovalStatus.Approved, ApprovalAction.Approved, approver, cleanNote, nowUtc);
            return true;
        }

        // اعتماد جزئي: يُحال للمستوى الذي فوق المعتمِد، بمهلة جديدة
        AddStep(ApprovalAction.Approved, approver.Level, approver.Id, approver.Name, cleanNote, nowUtc);
        CurrentLevel = approver.Level + 1;
        DueAtUtc = nowUtc + decisionWindow;
        return false;
    }

    /// <summary>
    /// لا معتمد مستقل في المستوى الذي بدأ منه الطلب (كلهم أطراف، أو لا أحد يملك صلاحية النوع في النطاق): يبدأ من
    /// <paramref name="level"/> بخطوة ظاهرة بسببها. لا ينزل الطلب، ولا يُعد ذلك تصعيداً لتجاوز المهلة.
    /// </summary>
    public bool StartAtIndependentLevel(int level, string note, DateTime nowUtc)
    {
        level = Math.Clamp(level, ApprovalLevels.Supervisor, ApprovalLevels.Executive);
        if (Status != ApprovalStatus.Pending || level <= CurrentLevel)
        {
            return false;
        }

        CurrentLevel = level;
        RequiredLevel = Math.Max(RequiredLevel, level);
        AddStep(ApprovalAction.Escalated, level, null, "النظام", Truncate(note, MaxNoteLength), nowUtc);
        return true;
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

    /// <summary>
    /// نتيجة تنفيذ القرار كما بلّغت بها الوحدة صاحبة المستند: <paramref name="failure"/> فارغ إن نُفِّذ، وإلا فسبب تعذّره.
    /// يعيد false إن لم يكن الطلب بانتظار تنفيذ (سُجلت النتيجة من قبل، فهذا حدث مُعاد).
    /// </summary>
    public bool RecordExecution(string? failure, DateTime nowUtc)
    {
        if (Execution != ApprovalExecution.Pending)
        {
            return false;
        }

        var reason = string.IsNullOrWhiteSpace(failure) ? null : Truncate(failure.Trim(), MaxNoteLength);
        Execution = reason is null ? ApprovalExecution.Executed : ApprovalExecution.Failed;
        ExecutionError = reason;
        ExecutedAtUtc = nowUtc;
        AddStep(reason is null ? ApprovalAction.Executed : ApprovalAction.ExecutionFailed, CurrentLevel, null, "النظام", reason, nowUtc);
        return true;
    }

    /// <summary>أُعيد تنفيذ أثر تعذّر تنفيذه فنجح: «منفّذ» بخطوة باسم من أعاد التنفيذ، والقرار ومعتمده كما هما.</summary>
    public bool RecordRecoveredExecution(string executedByName, DateTime nowUtc)
    {
        if (Execution != ApprovalExecution.Failed)
        {
            return false;
        }

        Execution = ApprovalExecution.Executed;
        ExecutionError = null;
        ExecutedAtUtc = nowUtc;
        AddStep(ApprovalAction.Executed, CurrentLevel, null, executedByName, "أُعيد التنفيذ بعد التعذّر", nowUtc);
        return true;
    }

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];

    private void Close(Decision decision, ApprovalStatus status, ApprovalAction action, Approver approver, string? note, DateTime nowUtc)
    {
        Status = status;
        DecidedAtUtc = nowUtc;
        DecidedByName = approver.Name;
        DecisionNote = note;
        Execution = ApprovalExecution.Pending;
        AddStep(action, approver.Level, approver.Id, approver.Name, note, nowUtc);
        Raise(new ApprovalDecidedEvent(Id, Type, SourceId, decision, approver.Id, approver.Name, note));
    }

    private void AddStep(ApprovalAction action, int level, Guid? actorId, string actorName, string? note, DateTime nowUtc) =>
        _steps.Add(new ApprovalStep(SequentialGuid.New(), Id, action, level, actorId, actorName, note, nowUtc));
}
