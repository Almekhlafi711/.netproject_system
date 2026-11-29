using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Domain.Partners;

/// <summary>الموزع يشتري البضاعة ويعيد بيعها في منطقته؛ والوكيل يبيع باسم الشركة مقابل عمولة.</summary>
public enum PartnerKind
{
    Distributor = 0,
    Agent = 1,
}

/// <summary>شريحة حافز كمي: إذا بلغت مشتريات الشريك الشهرية الكمية، يحصل على النسبة.</summary>
public sealed record IncentiveTierInput(decimal MinQuantity, decimal BonusPercent);

/// <summary>شروط الشريك التجارية القابلة للتعديل (FR-05).</summary>
public sealed record PartnerTerms(
    string Name,
    PartnerKind Kind,
    Guid? TerritoryId,
    string? ContactPerson,
    string? Phone,
    string? City,
    string? Address,
    decimal TradeDiscountPercent,
    int PaymentTermDays,
    decimal CreditLimit,
    DateOnly ContractStart,
    DateOnly? ContractEnd,
    string? Notes);

/// <summary>
/// الموزع أو الوكيل (FR-05): منطقته وشروطه التجارية — نسبة الخصم التجاري، وشرائح الحوافز الكمية،
/// وآجال السداد. وهو «مركز ربحية» مستقل يُحتسب صافي ربحه مثل المندوب (FR-26).
/// </summary>
public sealed class Partner : AuditableAggregateRoot
{
    private readonly List<PartnerIncentiveTier> _tiers = [];

    private Partner(Guid id, Guid companyId, Guid branchId, string code)
        : base(id)
    {
        CompanyId = companyId;
        BranchId = branchId;
        Code = code;
        IsActive = true;
    }

    private Partner()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TerritoryId { get; private set; }

    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public PartnerKind Kind { get; private set; }

    public string? ContactPerson { get; private set; }

    public string? Phone { get; private set; }

    public string? City { get; private set; }

    public string? Address { get; private set; }

    /// <summary>نسبة الخصم التجاري الثابت في عقد الشريك، تُخصم من كل طلبية.</summary>
    public decimal TradeDiscountPercent { get; private set; }

    /// <summary>أجل السداد بالأيام من تاريخ الطلبية.</summary>
    public int PaymentTermDays { get; private set; }

    /// <summary>الحد الائتماني: أقصى رصيد مفتوح مسموح؛ صفر يعني بلا حد.</summary>
    public decimal CreditLimit { get; private set; }

    /// <summary>بداية سريان عقد الشريك.</summary>
    public DateOnly ContractStart { get; private set; }

    /// <summary>نهاية العقد؛ فارغ يعني مفتوح المدة.</summary>
    public DateOnly? ContractEnd { get; private set; }

    public string? Notes { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>تجميد البيع الآجل (FR-31): يُفرض بتوصية معتمدة، فتمر كل طلبياته بالاعتماد حتى يُرفع.</summary>
    public bool CreditHold { get; private set; }

    /// <summary>سبب إيقاف البيع الآجل للشريك.</summary>
    public string? CreditHoldReason { get; private set; }

    /// <summary>وقت إيقاف البيع الآجل للشريك (UTC).</summary>
    public DateTime? CreditHoldAtUtc { get; private set; }

    public void HoldCredit(string reason, DateTime nowUtc)
    {
        CreditHold = true;
        CreditHoldReason = reason.Length > 300 ? reason[..300] : reason;
        CreditHoldAtUtc = nowUtc;
    }

    public void ReleaseCredit()
    {
        CreditHold = false;
        CreditHoldReason = null;
        CreditHoldAtUtc = null;
    }

    public IReadOnlyCollection<PartnerIncentiveTier> Tiers => _tiers.AsReadOnly();

    public static Result<Partner> Create(Guid companyId, Guid branchId, string code, PartnerTerms terms, IReadOnlyCollection<IncentiveTierInput> tiers)
    {
        var partner = new Partner(SequentialGuid.New(), companyId, branchId, code);
        var updated = partner.Update(terms, tiers);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        return partner;
    }

    /// <summary>مراجعة الخصم التجاري بقرار معتمد (FR-31): يسري على الطلبيات القادمة، والسابقة تحتفظ بلقطتها.</summary>
    public void AdjustTradeDiscount(decimal percent) => TradeDiscountPercent = Math.Clamp(Math.Round(percent, 2), 0, 100);

    public Result Update(PartnerTerms terms, IReadOnlyCollection<IncentiveTierInput> tiers)
    {
        // الشرائح تصاعدية بكميات مختلفة، وكل نسبة في حدود معقولة
        var ordered = tiers.OrderBy(t => t.MinQuantity).ToList();
        if (ordered.Select(t => t.MinQuantity).Distinct().Count() != ordered.Count
            || ordered.Any(t => t.MinQuantity <= 0 || t.BonusPercent <= 0 || t.BonusPercent > 30))
        {
            return Result.Failure(CustomersErrors.InvalidTiers);
        }

        Name = terms.Name.Trim();
        Kind = terms.Kind;
        TerritoryId = terms.TerritoryId;
        ContactPerson = terms.ContactPerson?.Trim();
        Phone = terms.Phone?.Trim();
        City = terms.City?.Trim();
        Address = terms.Address?.Trim();
        TradeDiscountPercent = terms.TradeDiscountPercent;
        PaymentTermDays = terms.PaymentTermDays;
        CreditLimit = terms.CreditLimit;
        ContractStart = terms.ContractStart;
        ContractEnd = terms.ContractEnd;
        Notes = terms.Notes?.Trim();

        _tiers.Clear();
        _tiers.AddRange(ordered.Select(t => new PartnerIncentiveTier(SequentialGuid.New(), Id, t.MinQuantity, t.BonusPercent)));
        return Result.Success();
    }

    public void SetActive(bool active) => IsActive = active;
}

/// <summary>شريحة حافز كمّي في عقد الشريك: كلما بلغت مسحوبات الشهر حدها استحق نسبة حافز أعلى.</summary>
public sealed class PartnerIncentiveTier : Entity
{
    internal PartnerIncentiveTier(Guid id, Guid partnerId, decimal minQuantity, decimal bonusPercent)
        : base(id)
    {
        PartnerId = partnerId;
        MinQuantity = minQuantity;
        BonusPercent = bonusPercent;
    }

    private PartnerIncentiveTier()
    {
    }

    public Guid PartnerId { get; private set; }

    /// <summary>الحد الأدنى لكمية مسحوبات الشهر لبلوغ الشريحة.</summary>
    public decimal MinQuantity { get; private set; }

    /// <summary>نسبة الحافز المئوية من صافي مسحوبات الشهر عند بلوغ الشريحة.</summary>
    public decimal BonusPercent { get; private set; }
}
