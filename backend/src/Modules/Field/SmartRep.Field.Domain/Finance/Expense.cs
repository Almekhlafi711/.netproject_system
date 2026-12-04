using SmartRep.Field.Domain.Trips;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Domain.Finance;

// ============================================================================
// المصروفات الميدانية (FR-14، UC-20)
// ============================================================================

public enum ExpenseCategory
{
    Fuel = 0,
    Meals = 1,
    Maintenance = 2,
    Parking = 3,
    Loading = 4,
    Communication = 5,
    Other = 6,
}

public enum ExpenseStatus
{
    Approved = 0,
    PendingApproval = 1,
    Rejected = 2,
}

/// <summary>
/// مصروف رحلة بمستند: يُسجَّل داخل رحلة مفتوحة (BR-10)، ويُقبل تلقائياً حتى حد السياسة،
/// وما فوقه يحتاج اعتماداً ومرفقاً يثبته. المعتمد منه يُخصم من النقدية المتوقعة في الإغلاق اليومي.
/// </summary>
public sealed class Expense : AuditableAggregateRoot
{
    private Expense(Guid id)
        : base(id)
    {
    }

    private Expense()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TeamId { get; private set; }

    public Guid RepId { get; private set; }

    public string RepName { get; private set; } = null!;

    public Guid TripId { get; private set; }

    public DateOnly Date { get; private set; }

    public ExpenseCategory Category { get; private set; }

    public decimal Amount { get; private set; }

    public string Description { get; private set; } = null!;

    /// <summary>صورة إيصال المصروف</summary>
    public Attachment? Attachment { get; private set; }

    public ExpenseStatus Status { get; private set; }

    /// <summary>وقت الصرف (UTC).</summary>
    public DateTime SpentAtUtc { get; private set; }

    public string? DecidedByName { get; private set; }

    public string? DecisionNote { get; private set; }

    public static Result<Expense> Record(
        RepRef rep, Trip trip, ExpenseCategory category, decimal amount, string description, Attachment? attachment, decimal autoApproveMax, DateOnly today, DateTime nowUtc)
    {
        if (trip.Status != TripStatus.Open)
        {
            return FieldErrors.NoOpenTrip;
        }

        if (amount <= 0)
        {
            return FieldErrors.InvalidAmount;
        }

        var needsApproval = amount > autoApproveMax;
        if (needsApproval && attachment is null)
        {
            return FieldErrors.ExpenseAttachmentRequired(autoApproveMax);
        }

        return new Expense(SequentialGuid.New())
        {
            CompanyId = rep.CompanyId,
            BranchId = rep.BranchId,
            TeamId = rep.TeamId,
            RepId = rep.Id,
            RepName = rep.Name,
            TripId = trip.Id,
            Date = today,
            Category = category,
            Amount = Money.Round(amount, 0),
            Description = description.Trim(),
            Attachment = attachment,
            Status = needsApproval ? ExpenseStatus.PendingApproval : ExpenseStatus.Approved,
            SpentAtUtc = nowUtc,
        };
    }

    /// <summary>
    /// يطلب المصروف فوق حد القبول التلقائي اعتماده: الطلب يُحفظ معه في معاملته، ويفتحه المحرك بعد الحفظ (F2.2b).
    /// </summary>
    public void RequestApproval(ApprovalRequestedEvent request)
    {
        if (Status != ExpenseStatus.PendingApproval || !request.IsFor(ApprovalTypes.Expense, Id))
        {
            throw new InvalidOperationException("لا يطلب الاعتماد إلا مصروف بانتظاره، بطلب له.");
        }

        Raise(request);
    }

    public Result Decide(bool approve, string decidedBy, string? note)
    {
        if (Status != ExpenseStatus.PendingApproval)
        {
            return Result.Failure(FieldErrors.InvalidStatus);
        }

        Status = approve ? ExpenseStatus.Approved : ExpenseStatus.Rejected;
        DecidedByName = decidedBy;
        DecisionNote = note;
        return Result.Success();
    }
}
