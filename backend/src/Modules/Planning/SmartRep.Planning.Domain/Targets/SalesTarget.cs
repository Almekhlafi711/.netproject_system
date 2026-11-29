using SmartRep.Planning.Domain.RoutePlans;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Planning.Domain.Targets;

public enum TargetStatus
{
    Draft = 0,
    Approved = 1,
}

/// <summary>سطر في مزيج المنتجات: هدف فئة بالقيمة والكمية.</summary>
public sealed record MixInput(string Category, decimal Amount, decimal Quantity);

/// <summary>
/// هدف المندوب الشهري (FR-08) بالقيمة والكمية، مربوط بمزيج المنتجات.
/// الإجمالي هو مجموع أسطر المزيج دائماً، فلا يمكن أن يختلف الهدف الكلي عن تفصيله.
/// ربطه بالمزيج يكشف «التحايل على الهدف» (FR-31): تحقيق القيمة ببيع الأصناف السهلة فقط.
/// </summary>
public sealed class SalesTarget : AuditableAggregateRoot
{
    private readonly List<TargetLine> _lines = [];

    private SalesTarget(Guid id)
        : base(id)
    {
    }

    private SalesTarget()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid RepId { get; private set; }

    public string RepName { get; private set; } = null!;

    public Guid? TeamId { get; private set; }

    /// <summary>أول يوم في الشهر المستهدف.</summary>
    public DateOnly Month { get; private set; }

    /// <summary>الهدف بالقيمة (صافي المبيعات) للشهر.</summary>
    public decimal AmountTarget { get; private set; }

    /// <summary>الهدف بالكمية للشهر.</summary>
    public decimal QuantityTarget { get; private set; }

    public TargetStatus Status { get; private set; }

    /// <summary>من وضع الهدف (المشرف).</summary>
    public Guid SetById { get; private set; }

    /// <summary>اسم واضع الهدف.</summary>
    public string SetByName { get; private set; } = null!;

    /// <summary>من اعتمد الهدف (مدير المبيعات).</summary>
    public Guid? ApprovedById { get; private set; }

    /// <summary>اسم المعتمد.</summary>
    public string? ApprovedByName { get; private set; }

    /// <summary>وقت الاعتماد (UTC).</summary>
    public DateTime? ApprovedAtUtc { get; private set; }

    public string? Notes { get; private set; }

    public IReadOnlyCollection<TargetLine> Lines => _lines.AsReadOnly();

    public static DateOnly MonthOf(DateOnly date) => new(date.Year, date.Month, 1);

    /// <summary>انتقل المندوب لفريق آخر: هدف الشهر الجاري وما بعده يُحتسب لفريقه الجديد.</summary>
    public void MoveToTeam(Guid? teamId) => TeamId = teamId;

    public static Result<SalesTarget> Create(
        Guid companyId, Guid branchId, Person rep, Guid? teamId, DateOnly month, IReadOnlyCollection<MixInput> mix, string? notes, Person setBy)
    {
        var target = new SalesTarget(SequentialGuid.New())
        {
            CompanyId = companyId,
            BranchId = branchId,
            RepId = rep.Id,
            RepName = rep.Name,
            TeamId = teamId,
            Month = MonthOf(month),
            Status = TargetStatus.Draft,
            SetById = setBy.Id,
            SetByName = setBy.Name,
        };

        var set = target.SetMix(mix, notes);
        if (set.IsFailure)
        {
            return set.Error;
        }

        return target;
    }

    public Result SetMix(IReadOnlyCollection<MixInput> mix, string? notes)
    {
        if (Status == TargetStatus.Approved)
        {
            return Result.Failure(PlanningErrors.TargetApproved);
        }

        if (mix.Count == 0
            || mix.Any(m => string.IsNullOrWhiteSpace(m.Category) || m.Amount <= 0 || m.Quantity < 0)
            || mix.Select(m => m.Category.Trim()).Distinct().Count() != mix.Count)
        {
            return Result.Failure(PlanningErrors.InvalidMix);
        }

        _lines.Clear();
        _lines.AddRange(mix.Select(m => new TargetLine(SequentialGuid.New(), Id, m.Category.Trim(), m.Amount, m.Quantity)));
        AmountTarget = mix.Sum(m => m.Amount);
        QuantityTarget = mix.Sum(m => m.Quantity);
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        return Result.Success();
    }

    /// <summary>الاعتماد يثبّت الهدف (BR-02: ليس من وضعه).</summary>
    public Result Approve(Person approver, DateTime nowUtc)
    {
        if (Status == TargetStatus.Approved)
        {
            return Result.Failure(PlanningErrors.TargetApproved);
        }

        if (approver.Id == SetById)
        {
            return Result.Failure(PlanningErrors.SelfApproval);
        }

        Status = TargetStatus.Approved;
        ApprovedById = approver.Id;
        ApprovedByName = approver.Name;
        ApprovedAtUtc = nowUtc;
        return Result.Success();
    }
}

/// <summary>سطر في مزيج الهدف: فئة بقيمتها وكميتها المستهدفة.</summary>
public sealed class TargetLine : Entity
{
    internal TargetLine(Guid id, Guid targetId, string category, decimal amount, decimal quantity)
        : base(id)
    {
        SalesTargetId = targetId;
        Category = category;
        Amount = amount;
        Quantity = quantity;
    }

    private TargetLine()
    {
    }

    public Guid SalesTargetId { get; private set; }

    public string Category { get; private set; } = null!;

    public decimal Amount { get; private set; }

    public decimal Quantity { get; private set; }
}
