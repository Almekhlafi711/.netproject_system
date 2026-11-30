using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Domain.Branches;

/// <summary>بيانات الفرع كما يملكها الـ ERP.</summary>
public sealed record BranchSourceData(
    string Code, string Name, string? City, string? Address, string? Phone, string? CostCenterCode, bool IsActive);

/// <summary>أثر تطبيق نسخة واردة على الفرع.</summary>
public enum BranchSourceChange
{
    Unchanged,
    Updated,
    Deactivated,
    Reactivated,
}

/// <summary>
/// الفرع (FR-01): نسخة قراءة من مجال المحاسبة في نظام الـ ERP، برمز مركز تكلفته (ADR-0007). وحدة النطاق لمدير المبيعات:
/// يرى بيانات فرعه فقط (الجدول 3-1). رمز الفرع يدخل في الترقيم الرسمي للمستندات (مثل INV-B01-2026-000123).
/// لا يُنشأ ولا يُعدَّل ولا يُوقف في المنصة: كل ذلك من المزامنة وحدها، ولا يُحذف أبداً لأن تاريخ عملياته باقٍ.
/// </summary>
public sealed class Branch : AuditableAggregateRoot, IExternallyOwned
{
    public const int NameMaxLength = 150;
    public const int CostCenterMaxLength = 30;

    private Branch(Guid id, Guid companyId)
        : base(id)
    {
        CompanyId = companyId;
    }

    private Branch()
    {
    }

    public Guid CompanyId { get; private set; }

    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public string? City { get; private set; }

    public string? Address { get; private set; }

    public string? Phone { get; private set; }

    /// <summary>رمز مركز التكلفة المحاسبي للفرع في الـ ERP.</summary>
    public string? CostCenterCode { get; private set; }

    /// <summary>الفرع الموقوف في الـ ERP: لا عمليات جديدة فيه، وما أُنشئ قبل الإيقاف يُستكمل ويُرسل (القرار D4).</summary>
    public bool IsActive { get; private set; }

    public string? ExternalId { get; private set; }

    public string? SourceSystem { get; private set; }

    public DateTime? SyncedAtUtc { get; private set; }

    public DateTime? SourceModifiedAtUtc { get; private set; }

    /// <summary>فرع جديد وصل من الـ ERP.</summary>
    public static Result<Branch> FromSource(
        Guid companyId, string externalId, string sourceSystem, BranchSourceData data, DateTime sourceModifiedAtUtc, DateTime nowUtc)
    {
        var branch = new Branch(SequentialGuid.New(), companyId) { IsActive = data.IsActive };
        var applied = branch.ApplyFromSource(externalId, sourceSystem, data, sourceModifiedAtUtc, nowUtc);
        return applied.IsFailure ? applied.Error : branch;
    }

    /// <summary>
    /// تطبيق نسخة واردة من الـ ERP (أو ربط فرع محلي قائم بمقابله في الـ ERP بالرمز، دون فقد أي بيانات). النسخة الأقدم من
    /// المحفوظة لا تُطبَّق. إيقاف الفرع هناك يُقبل دائماً (المالك هو الـ ERP) ويرفع حدثاً يُنبَّه به المعنيون.
    /// </summary>
    public Result<BranchSourceChange> ApplyFromSource(
        string externalId, string sourceSystem, BranchSourceData data, DateTime sourceModifiedAtUtc, DateTime nowUtc)
    {
        var code = CodeFormat.Normalize(data.Code);
        if (!CodeFormat.IsValidDocumentCode(code))
        {
            return OrganizationErrors.InvalidBranchCode(data.Code);
        }

        if (string.IsNullOrWhiteSpace(data.Name) || data.Name.Trim().Length > NameMaxLength)
        {
            return OrganizationErrors.InvalidBranchName;
        }

        if (data.CostCenterCode?.Trim().Length > CostCenterMaxLength)
        {
            return OrganizationErrors.InvalidCostCenter;
        }

        if (ExternalId is not null && (ExternalId != externalId || SourceSystem != sourceSystem))
        {
            return OrganizationErrors.BranchLinkedElsewhere(Code);
        }

        if (ExternalId is not null && SourceModifiedAtUtc is not null && !ExternalOwnership.IsNewer(SourceModifiedAtUtc, sourceModifiedAtUtc))
        {
            return BranchSourceChange.Unchanged;
        }

        var wasActive = IsActive;
        var isNew = Code is null;
        ExternalId = externalId;
        SourceSystem = sourceSystem;
        Code = code;
        Name = data.Name.Trim();
        City = Clean(data.City);
        Address = Clean(data.Address);
        Phone = Clean(data.Phone);
        CostCenterCode = Clean(data.CostCenterCode);
        IsActive = data.IsActive;
        SourceModifiedAtUtc = sourceModifiedAtUtc;
        SyncedAtUtc = nowUtc;

        if (!isNew && wasActive && !IsActive)
        {
            Raise(new BranchDeactivatedEvent(Id, CompanyId, Code, Name));
            return BranchSourceChange.Deactivated;
        }

        return !isNew && !wasActive && IsActive ? BranchSourceChange.Reactivated : BranchSourceChange.Updated;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>أوقف الـ ERP فرعاً كان نشطاً: يُنبَّه مدير مبيعات الفرع ومسؤول النظام (القرار D4).</summary>
public sealed record BranchDeactivatedEvent(Guid BranchId, Guid CompanyId, string Code, string Name) : DomainEvent;
