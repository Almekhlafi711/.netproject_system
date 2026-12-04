using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Domain.Finance;

// ============================================================================
// العهد والأصول (FR-16، UC-22): طلب ← اعتماد ← تسليم بمحضر ← تسوية بمرفق
// ============================================================================

public enum CustodyKind
{
    /// <summary>سلفة نقدية لمصروفات ميدانية، تُسوّى بإرجاع المتبقي.</summary>
    Cash = 0,

    /// <summary>أصل (جهاز، طابعة، ميزان، ثلاجة عرض...) يُسلَّم ويُسترد.</summary>
    Asset = 1,
}

public enum CustodyStatus
{
    PendingApproval = 0,
    Approved = 1,
    Delivered = 2,
    Settled = 3,
    Rejected = 4,
}

/// <summary>عهدة لدى مندوب: سلفة نقدية أو أصل (جهاز، طابعة...) بدورة طلب ثم اعتماد ثم تسليم ثم تسوية.</summary>
public sealed class Custody : AuditableAggregateRoot
{
    private Custody(Guid id)
        : base(id)
    {
    }

    private Custody()
    {
    }

    public string Number { get; private set; } = null!;

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TeamId { get; private set; }

    /// <summary>صاحب العهدة (المسؤول عنها بعد تسليمها).</summary>
    public Guid HolderId { get; private set; }

    /// <summary>اسم المندوب حامل العهدة.</summary>
    public string HolderName { get; private set; } = null!;

    public CustodyKind Kind { get; private set; }

    public string Title { get; private set; } = null!;

    public string? Description { get; private set; }

    public decimal Amount { get; private set; }

    /// <summary>المستخدم الذي طلب العهدة.</summary>
    public Guid RequestedById { get; private set; }

    public string RequestedByName { get; private set; } = null!;

    public DateTime RequestedAtUtc { get; private set; }

    public CustodyStatus Status { get; private set; }

    /// <summary>اسم من اعتمد العهدة.</summary>
    public string? ApprovedByName { get; private set; }

    /// <summary>وقت الاعتماد (UTC).</summary>
    public DateTime? ApprovedAtUtc { get; private set; }

    /// <summary>اسم من سلّم العهدة.</summary>
    public string? DeliveredByName { get; private set; }

    /// <summary>وقت التسليم (UTC).</summary>
    public DateTime? DeliveredAtUtc { get; private set; }

    /// <summary>إيصال التسليم الموقّع</summary>
    public Attachment? DeliveryAttachment { get; private set; }

    /// <summary>اسم من سوّى العهدة.</summary>
    public string? SettledByName { get; private set; }

    /// <summary>وقت التسوية (UTC).</summary>
    public DateTime? SettledAtUtc { get; private set; }

    /// <summary>للسلفة: المبلغ المعاد نقداً (والفرق = ما صُرف بمستندات). للأصل: القيمة المستردة.</summary>
    public decimal? SettledAmount { get; private set; }

    /// <summary>ملاحظة التسوية.</summary>
    public string? SettlementNote { get; private set; }

    /// <summary>مستند التسوية</summary>
    public Attachment? SettlementAttachment { get; private set; }

    /// <summary>سبب رفض الطلب.</summary>
    public string? RejectReason { get; private set; }

    public static Custody Request(
        string number, Guid companyId, Guid branchId, Guid? teamId, (Guid Id, string Name) holder, CustodyKind kind, string title, string? description,
        decimal amount, (Guid Id, string Name) requestedBy, DateTime nowUtc) => new(SequentialGuid.New())
        {
            Number = number,
            CompanyId = companyId,
            BranchId = branchId,
            TeamId = teamId,
            HolderId = holder.Id,
            HolderName = holder.Name,
            Kind = kind,
            Title = title.Trim(),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            Amount = Money.Round(amount, 0),
            RequestedById = requestedBy.Id,
            RequestedByName = requestedBy.Name,
            RequestedAtUtc = nowUtc,
            Status = CustodyStatus.PendingApproval,
        };

    public Result Decide(bool approve, string decidedBy, string? note, DateTime nowUtc)
    {
        if (Status != CustodyStatus.PendingApproval)
        {
            return Result.Failure(FieldErrors.InvalidStatus);
        }

        if (approve)
        {
            Status = CustodyStatus.Approved;
            ApprovedByName = decidedBy;
            ApprovedAtUtc = nowUtc;
        }
        else
        {
            Status = CustodyStatus.Rejected;
            RejectReason = note;
        }

        return Result.Success();
    }

    /// <summary>
    /// تطلب العهدة اعتمادها: الطلب يُحفظ معها في معاملتها، ويفتحه المحرك بعد الحفظ (F2.2b).
    /// </summary>
    public void RequestApproval(ApprovalRequestedEvent request)
    {
        if (Status != CustodyStatus.PendingApproval || !request.IsFor(ApprovalTypes.Custody, Id))
        {
            throw new InvalidOperationException("لا تطلب الاعتماد إلا عهدة بانتظاره، بطلب لها.");
        }

        Raise(request);
    }

    /// <summary>التسليم الفعلي بمحضر: من لحظتها صاحب العهدة مسؤول عنها.</summary>
    public Result Deliver(string deliveredBy, Attachment? attachment, DateTime nowUtc)
    {
        if (Status != CustodyStatus.Approved)
        {
            return Result.Failure(FieldErrors.InvalidStatus);
        }

        Status = CustodyStatus.Delivered;
        DeliveredByName = deliveredBy;
        DeliveredAtUtc = nowUtc;
        DeliveryAttachment = attachment;
        return Result.Success();
    }

    /// <summary>التسوية: إرجاع الأصل أو تصفية السلفة بمستند، ولا تسوية لعهدة لم تُسلَّم.</summary>
    public Result Settle(string settledBy, decimal settledAmount, string? note, Attachment? attachment, DateTime nowUtc)
    {
        if (Status != CustodyStatus.Delivered)
        {
            return Result.Failure(FieldErrors.InvalidStatus);
        }

        if (settledAmount < 0 || settledAmount > Amount)
        {
            return Result.Failure(FieldErrors.InvalidAmount);
        }

        Status = CustodyStatus.Settled;
        SettledByName = settledBy;
        SettledAtUtc = nowUtc;
        SettledAmount = settledAmount;
        SettlementNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        SettlementAttachment = attachment;
        return Result.Success();
    }
}
