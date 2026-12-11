using SmartRep.Inventory.Domain.Documents;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Domain.Variances;

/// <summary>
/// حالة فرق استلام لجولة عدّ واحدة من تحويل (F5.5). نطاقها الدفعة الحالية وحدها: الفرق = المبلَّغ − المصروف في هذا السند،
/// ورصيد الوجهة السابق لا يدخلها. تحمل الحقول المنفصلة (D5.7): مكان البضاعة وحالتها لكل صنف، والعهدة، والمتابعة، ومن تُسمع
/// إفادته، والطرف المنسوب إليه، وحالة المسؤولية، ونسبة الخسارة، والمسؤولية المالية («غير محددة» دائماً هنا).
/// السماع قبل الاعتماد: المرسل يُسمع دائماً، وسماعه لا يحمّله شيئاً؛ ثم يقرر معتمد مستقل في المحرك (D5.8).
/// </summary>
public sealed class TransferVariance : AuditableAggregateRoot
{
    /// <summary>نوع المستند على حركات التسوية.</summary>
    public const string DocumentKind = "TransferVariance";

    private readonly List<TransferVarianceLine> _lines = [];

    private TransferVariance(Guid id)
        : base(id)
    {
    }

    private TransferVariance()
    {
    }

    public string Number { get; private set; } = null!;

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TeamId { get; private set; }

    public Guid? RepId { get; private set; }

    /// <summary>التحويل الذي اكتُشف الفرق عند استلامه.</summary>
    public Guid TransferId { get; private set; }

    /// <summary>رقم التحويل كما كان وقت الاستلام.</summary>
    public string TransferNumber { get; private set; } = null!;

    /// <summary>جولة العدّ في التحويل (1 للاستلام الأول، وتزيد بكل إعادة عدّ).</summary>
    public int Round { get; private set; }

    /// <summary>موقع المصدر (المرسل).</summary>
    public Guid FromLocationId { get; private set; }

    /// <summary>اسم موقع المصدر وقت الاستلام.</summary>
    public string FromName { get; private set; } = null!;

    /// <summary>موقع الوجهة (المستلم).</summary>
    public Guid ToLocationId { get; private set; }

    /// <summary>اسم موقع الوجهة وقت الاستلام.</summary>
    public string ToName { get; private set; } = null!;

    public VarianceStatus Status { get; private set; }

    /// <summary>يوم العمل بتوقيت الشركة، للسقف اليومي للتسويات الآلية (القرار 3).</summary>
    public DateOnly BusinessDay { get; private set; }

    /// <summary>قيمة فروق المستند بتكلفة الصرف، النقص والزيادة دون مقاصة.</summary>
    public decimal DocumentValue { get; private set; }

    /// <summary>من صرف التحويل من المصدر.</summary>
    public Guid SenderId { get; private set; }

    /// <summary>اسم المرسل وقت الاستلام.</summary>
    public string SenderName { get; private set; } = null!;

    /// <summary>من أكد الاستلام وعدّ البضاعة.</summary>
    public Guid ReceiverId { get; private set; }

    /// <summary>اسم المستلم وقت الاستلام.</summary>
    public string ReceiverName { get; private set; } = null!;

    /// <summary>ملاحظة المستلم عند الاستلام.</summary>
    public string? ReceiveNote { get; private set; }

    /// <summary>العهدة: من كانت البضاعة في عهدته عند اكتشاف الفرق (المستلم، في موقع الوجهة).</summary>
    public Guid CustodyHolderId { get; private set; }

    /// <summary>اسم من البضاعة في عهدته.</summary>
    public string CustodyHolderName { get; private set; } = null!;

    /// <summary>المتابعة: من عليه الإجراء التالي الآن.</summary>
    public VarianceFollowUp FollowUp { get; private set; }

    /// <summary>من تُسمع إفادته: المرسل دائماً.</summary>
    public Guid StatementPartyId { get; private set; }

    /// <summary>اسم من تُسمع إفادته.</summary>
    public string StatementPartyName { get; private set; } = null!;

    /// <summary>حالة الإفادة: لم تُطلب، مطلوبة، أكّد، اعترض، لم يرد.</summary>
    public StatementStatus StatementStatus { get; private set; }

    /// <summary>نص إفادة الطرف (سبب الاعتراض أو تعليق التأكيد).</summary>
    public string? StatementNote { get; private set; }

    /// <summary>وقت طلب الإفادة وإتاحتها للطرف؛ تبدأ منه المهلة.</summary>
    public DateTime? StatementRequestedAtUtc { get; private set; }

    /// <summary>مهلة الرد؛ بعدها يُصعَّد «لم يرد» (القرار 2).</summary>
    public DateTime? StatementDueAtUtc { get; private set; }

    /// <summary>وقت رد الطرف، أو وقت تسجيل «لم يرد».</summary>
    public DateTime? StatementAtUtc { get; private set; }

    /// <summary>المسؤولية عن الفرق: غير محسومة حتى تنفيذ القرار، ثم محسومة بنتيجته.</summary>
    public ResponsibilityStatus ResponsibilityStatus { get; private set; }

    /// <summary>بِمَ حُسمت المسؤولية عند التنفيذ.</summary>
    public string? ResponsibilityNote { get; private set; }

    /// <summary>المسؤولية المالية الشخصية: غير محددة حتى قرار لاحق (سبرنت 9).</summary>
    public FinancialLiability FinancialLiability { get; private set; }

    /// <summary>تقييم التسامح كاملاً بإصدار السياسات وحساب القرار (JSON)، مؤهلاً كان أو لا.</summary>
    public string Evaluation { get; private set; } = null!;

    public string? DecidedByName { get; private set; }

    public string? DecisionNote { get; private set; }

    public DateTime? DecidedAtUtc { get; private set; }

    /// <summary>وقت تنفيذ التسوية بحركاتها.</summary>
    public DateTime? SettledAtUtc { get; private set; }

    /// <summary>سبب آخر تعذّر في التنفيذ.</summary>
    public string? FailureReason { get; private set; }

    public IReadOnlyCollection<TransferVarianceLine> Lines => _lines.AsReadOnly();

    /// <summary>
    /// يفتح حالة الفرق لجولة العدّ الأخيرة في التحويل. لكل صنف ناقص سبب من المستلم (نقص في الصرف، تالف، مفقود)، والزيادة
    /// «زيادة في الصرف» دائماً.
    /// </summary>
    public static Result<TransferVariance> Open(
        StockTransfer transfer, string number, IReadOnlyDictionary<Guid, VarianceReason> reasons, DateTime nowUtc, DateOnly businessDay)
    {
        if (transfer.Status != TransferStatus.PendingVariance || transfer.ReceivedById is null)
        {
            return InventoryErrors.InvalidStatus;
        }

        var variance = new TransferVariance(SequentialGuid.New())
        {
            Number = number,
            CompanyId = transfer.CompanyId,
            BranchId = transfer.BranchId,
            TeamId = transfer.TeamId,
            RepId = transfer.RepId,
            TransferId = transfer.Id,
            TransferNumber = transfer.Number,
            Round = transfer.Round,
            FromLocationId = transfer.FromLocationId,
            FromName = transfer.FromName,
            ToLocationId = transfer.ToLocationId,
            ToName = transfer.ToName,
            BusinessDay = businessDay,
            SenderId = transfer.DispatchedById,
            SenderName = transfer.DispatchedByName,
            ReceiverId = transfer.ReceivedById.Value,
            ReceiverName = transfer.ReceivedByName!,
            ReceiveNote = transfer.ReceiveNote,
            CustodyHolderId = transfer.ReceivedById.Value,
            CustodyHolderName = transfer.ReceivedByName!,
            StatementPartyId = transfer.DispatchedById,
            StatementPartyName = transfer.DispatchedByName,
            StatementStatus = StatementStatus.NotRequested,
            Status = VarianceStatus.AwaitingStatement,
            FollowUp = VarianceFollowUp.None,
            Evaluation = "{}",
        };

        foreach (var line in transfer.Lines.Where(l => l.Received is { } r && r != l.Dispatched))
        {
            var reported = line.Received!.Value;
            VarianceReason reason;
            if (reported > line.Dispatched)
            {
                reason = VarianceReason.OverDispatched;
            }
            else if (reasons.TryGetValue(line.ProductId, out var claimed) && claimed is not VarianceReason.OverDispatched)
            {
                reason = claimed;
            }
            else
            {
                return InventoryErrors.VarianceReasonRequired;
            }

            variance._lines.Add(new TransferVarianceLine(SequentialGuid.New(), variance.Id, line.Product, line.Dispatched, reported, reason));
        }

        variance.DocumentValue = variance._lines.Sum(l => l.Value);
        return variance;
    }

    /// <summary>يحفظ التقييم كما حُسب (JSON).</summary>
    public void RecordEvaluation(string evaluation) => Evaluation = evaluation;

    /// <summary>تسوية آلية ضمن حد التسامح: تحسم المسؤولية بأنها خسارة طريق ضمن الحد، ولا تحدد مسؤولية مالية.</summary>
    public Result MarkAutoSettled(DateTime nowUtc)
    {
        if (Status != VarianceStatus.AwaitingStatement || StatementStatus != StatementStatus.NotRequested)
        {
            return Result.Failure(InventoryErrors.InvalidStatus);
        }

        foreach (var line in _lines)
        {
            line.Attribute();
        }

        Status = VarianceStatus.AutoSettled;
        FollowUp = VarianceFollowUp.None;
        ResponsibilityStatus = ResponsibilityStatus.Determined;
        ResponsibilityNote = "سُوّي آلياً ضمن حد التسامح: تلف أو فقد في الطريق";
        DecidedByName = "system:auto-tolerance";
        DecidedAtUtc = nowUtc;
        SettledAtUtc = nowUtc;
        return Result.Success();
    }

    /// <summary>يطلب إفادة المرسل بمهلة (D5.7، القرار 2).</summary>
    public void RequestStatement(DateTime nowUtc, DateTime dueAtUtc)
    {
        Status = VarianceStatus.AwaitingStatement;
        StatementStatus = StatementStatus.Requested;
        StatementRequestedAtUtc = nowUtc;
        StatementDueAtUtc = dueAtUtc;
        FollowUp = VarianceFollowUp.Sender;
    }

    /// <summary>
    /// إفادة الطرف المسموعة إفادته، مرة واحدة: تأكيد أو اعتراض بملاحظة. لا تحذف الواقعة ولا تغيّر الكميات؛ ثم يُطلب الاعتماد.
    /// </summary>
    public Result SubmitStatement(Actor by, bool confirm, string? note, DateTime nowUtc)
    {
        if (Status != VarianceStatus.AwaitingStatement || StatementStatus != StatementStatus.Requested)
        {
            return Result.Failure(InventoryErrors.InvalidStatus);
        }

        if (by.Id != StatementPartyId)
        {
            return Result.Failure(InventoryErrors.NotStatementParty);
        }

        StatementNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        AwaitApproval(confirm ? StatementStatus.Confirmed : StatementStatus.Contested, nowUtc);
        return Result.Success();
    }

    /// <summary>انقضت المهلة دون رد: «لم يرد» ويُطلب الاعتماد. لا يُعد موافقة ولا إقراراً بالمسؤولية (القرار 2).</summary>
    public bool ExpireStatement(DateTime nowUtc)
    {
        if (Status != VarianceStatus.AwaitingStatement || StatementStatus != StatementStatus.Requested || nowUtc < StatementDueAtUtc)
        {
            return false;
        }

        AwaitApproval(StatementStatus.NoResponse, nowUtc);
        return true;
    }

    /// <summary>نُفّذت التسوية المعتمدة (أو أُعيد تنفيذها بعد تعذّر): تُنسب الكميات وتُحسم المسؤولية دون المالية.</summary>
    public Result MarkSettled(string decidedBy, string? note, DateTime nowUtc)
    {
        if (Status is not (VarianceStatus.AwaitingApproval or VarianceStatus.SettlementFailed))
        {
            return Result.Failure(InventoryErrors.InvalidStatus);
        }

        foreach (var line in _lines)
        {
            line.Attribute();
        }

        var recovered = Status == VarianceStatus.SettlementFailed;
        RecordDecision(decidedBy, note, nowUtc);
        Status = VarianceStatus.Settled;
        FollowUp = VarianceFollowUp.None;
        FailureReason = null;
        SettledAtUtc = nowUtc;
        ResponsibilityStatus = ResponsibilityStatus.Determined;
        ResponsibilityNote = $"اعتمده {DecidedByName} بعد إفادة المرسل ({StatementLabel(StatementStatus)})";
        if (recovered)
        {
            // إعادة تنفيذ بعد التعذّر: المحرك يسجّل «منفّذ» باسم من أعاد التنفيذ، والقرار يبقى لمعتمده
            Raise(new ApprovalExecutionRecoveredEvent(ApprovalTypes.TransferVariance, Id, decidedBy));
        }

        return Result.Success();
    }

    /// <summary>اعتُمد وتعذّر التنفيذ: تبقى الحالة مفتوحة بسببها، والمتابعة لمعتمد يعيد التنفيذ.</summary>
    public Result MarkSettlementFailed(string decidedBy, string? note, string reason, DateTime nowUtc)
    {
        if (Status is not (VarianceStatus.AwaitingApproval or VarianceStatus.SettlementFailed))
        {
            return Result.Failure(InventoryErrors.InvalidStatus);
        }

        RecordDecision(decidedBy, note, nowUtc);
        Status = VarianceStatus.SettlementFailed;
        FollowUp = VarianceFollowUp.Approver;
        FailureReason = reason.Length <= 500 ? reason : reason[..500];
        return Result.Success();
    }

    /// <summary>رُفض أو أُعيد: تُغلق الجولة، ويُعاد العدّ (جولة جديدة بإفادة جديدة).</summary>
    public Result SendToRecount(string decidedBy, string? note, DateTime nowUtc)
    {
        if (Status != VarianceStatus.AwaitingApproval)
        {
            return Result.Failure(InventoryErrors.InvalidStatus);
        }

        RecordDecision(decidedBy, note, nowUtc);
        Status = VarianceStatus.SentToRecount;
        FollowUp = VarianceFollowUp.Receiver;
        return Result.Success();
    }

    /// <summary>هل المستخدم طرف في الواقعة (المرسل أو المستلم)؟ الطرف لا يعتمد ولا يعيد التنفيذ (D5.8).</summary>
    public bool IsParty(Guid userId) => userId == SenderId || userId == ReceiverId || userId == StatementPartyId;

    private static string StatementLabel(StatementStatus status) => status switch
    {
        StatementStatus.Confirmed => "أكد",
        StatementStatus.Contested => "اعترض",
        StatementStatus.NoResponse => "لم يرد",
        _ => "لم تُطلب",
    };

    private void AwaitApproval(StatementStatus outcome, DateTime nowUtc)
    {
        StatementStatus = outcome;
        StatementAtUtc = nowUtc;
        Status = VarianceStatus.AwaitingApproval;
        FollowUp = VarianceFollowUp.Approver;

        // الزيادة التي لم يؤكد المرسل صرفها مجهولة المصدر (القرار 5)
        foreach (var line in _lines)
        {
            line.MarkUnknownSource(outcome != StatementStatus.Confirmed);
        }

        var summary = string.Join("، ", _lines.Select(l => l.Shortage > 0 ? $"{l.ProductName} نقص {l.Shortage:0.##}" : $"{l.ProductName} زيادة {l.Overage:0.##}"));
        Raise(new ApprovalRequestedEvent(
            ApprovalTypes.TransferVariance, Id, $"فرق استلام {TransferNumber}", Number,
            $"{summary} · إفادة المرسل: {StatementLabel(outcome)}", DocumentValue, DocumentValue, CompanyId, BranchId, TeamId,
            ReceiverId, ReceiverName, new[] { ReceiverId, SenderId, StatementPartyId }.Distinct().ToList()));
    }

    private void RecordDecision(string decidedBy, string? note, DateTime nowUtc)
    {
        // القرار لمعتمده: إعادة التنفيذ لا تغيّر من اعتمد ولا ملاحظته
        DecidedByName ??= decidedBy;
        DecisionNote = string.IsNullOrWhiteSpace(note) ? DecisionNote : note.Trim();
        DecidedAtUtc ??= nowUtc;
    }
}
