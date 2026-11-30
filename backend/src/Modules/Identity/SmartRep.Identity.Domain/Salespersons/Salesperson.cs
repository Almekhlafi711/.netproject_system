using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Domain.Salespersons;

/// <summary>أثر تطبيق نسخة واردة من الـ ERP على المندوب.</summary>
public sealed record SalespersonChange(bool Applied, bool Deactivated, bool Reactivated, Guid? MovedFromBranchId)
{
    public static SalespersonChange None { get; } = new(false, false, false, null);

    public bool BranchMoved => MovedFromBranchId is not null;
}

/// <summary>
/// مندوب مبيعات في نظام الـ ERP (ADR-0007، الوحدة 2): نسخة قراءة برمزه الذي تُنسب إليه الفواتير والعملاء هناك، وفرعه
/// وحالته. حساب المندوب في المنصة يُربط به واحداً لواحد (D1)، وفرع الحساب يتبع فرعه (D2)، وإيقافه هناك يعطّل الحساب (D3).
/// <see cref="BranchId"/> فرعه في الـ ERP دائماً؛ وفرع الحساب يلحق به فوراً، أو عند إغلاق رحلته إن كانت مفتوحة، فلا حالة
/// «معلّقة» تُخزَّن ولا تتقادم.
/// </summary>
public sealed class Salesperson : AggregateRoot, IAuditable, IExternallyOwned
{
    public const int CodeMaxLength = 30;
    public const int NameMaxLength = 150;
    public const int PhoneMaxLength = 30;

    private Salesperson(Guid id, Guid companyId)
        : base(id)
    {
        CompanyId = companyId;
    }

    private Salesperson()
    {
    }

    public Guid CompanyId { get; private set; }

    /// <summary>رمز المندوب في الـ ERP.</summary>
    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public string? Phone { get; private set; }

    /// <summary>فرع المندوب في الـ ERP (معرّف الفرع المُزامَن في المنصة).</summary>
    public Guid BranchId { get; private set; }

    /// <summary>الموقوف في الـ ERP: حسابه معطّل، ولا يُربط به حساب جديد.</summary>
    public bool IsActive { get; private set; }

    /// <summary>حساب الدخول المربوط به (واحد لواحد)؛ فارغ = لم يُنشأ له حساب بعد.</summary>
    public Guid? UserId { get; private set; }

    public string? ExternalId { get; private set; }

    public string? SourceSystem { get; private set; }

    public DateTime? SyncedAtUtc { get; private set; }

    public DateTime? SourceModifiedAtUtc { get; private set; }

    public DateTime CreatedAtUtc { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTime? ModifiedAtUtc { get; set; }

    public Guid? ModifiedBy { get; set; }

    public static Result<Salesperson> FromSource(
        Guid companyId, string externalId, string sourceSystem, string code, string name, string? phone, Guid branchId, bool isActive,
        DateTime sourceModifiedAtUtc, DateTime nowUtc)
    {
        var salesperson = new Salesperson(SequentialGuid.New(), companyId) { BranchId = branchId, IsActive = isActive };
        var applied = salesperson.ApplyFromSource(externalId, sourceSystem, code, name, phone, branchId, isActive, sourceModifiedAtUtc, nowUtc);
        return applied.IsFailure ? applied.Error : salesperson;
    }

    /// <summary>
    /// تطبيق نسخة واردة من الـ ERP. النسخة الأقدم من المحفوظة لا تُطبَّق. يعيد ما تغيّر ليطبّق المعالج أثره على الحساب
    /// المربوط: الإيقاف (تعطيل فوري)، والنقل بين الفروع (فوراً، أو بعد إغلاق الرحلة المفتوحة).
    /// </summary>
    public Result<SalespersonChange> ApplyFromSource(
        string externalId, string sourceSystem, string code, string name, string? phone, Guid branchId, bool isActive,
        DateTime sourceModifiedAtUtc, DateTime nowUtc)
    {
        var trimmedCode = code.Trim();
        if (trimmedCode.Length is 0 or > CodeMaxLength)
        {
            return IdentityErrors.InvalidSalespersonCode(code);
        }

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > NameMaxLength)
        {
            return IdentityErrors.InvalidSalespersonName;
        }

        if (ExternalId is not null && (ExternalId != externalId || SourceSystem != sourceSystem))
        {
            return IdentityErrors.SalespersonLinkedElsewhere(trimmedCode);
        }

        if (ExternalId is not null && !ExternalOwnership.IsNewer(SourceModifiedAtUtc, sourceModifiedAtUtc))
        {
            return SalespersonChange.None;
        }

        var isNew = ExternalId is null;
        var fromBranch = BranchId;
        var wasActive = IsActive;

        ExternalId = externalId;
        SourceSystem = sourceSystem;
        Code = trimmedCode;
        Name = name.Trim();
        Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim()[..Math.Min(phone.Trim().Length, PhoneMaxLength)];
        BranchId = branchId;
        IsActive = isActive;
        SourceModifiedAtUtc = sourceModifiedAtUtc;
        SyncedAtUtc = nowUtc;

        if (isNew)
        {
            return new SalespersonChange(true, false, false, null);
        }

        return new SalespersonChange(true, wasActive && !isActive, !wasActive && isActive, branchId != fromBranch ? fromBranch : null);
    }

    /// <summary>ربط حساب دخول بهذا المندوب (D1): المندوب نشط، وغير مربوط بحساب آخر.</summary>
    public Result LinkTo(Guid userId)
    {
        if (!IsActive)
        {
            return Result.Failure(IdentityErrors.SalespersonInactive(Code));
        }

        if (UserId is { } linked && linked != userId)
        {
            return Result.Failure(IdentityErrors.SalespersonAlreadyLinked(Code));
        }

        UserId = userId;
        return Result.Success();
    }

    /// <summary>فك الربط (الحساب لم يعد مندوباً)، فيصير المندوب متاحاً لحساب آخر.</summary>
    public void Unlink() => UserId = null;

    /// <summary>عُطّل حساب المندوب لأن الـ ERP أوقفه (D3): يُنبَّه مشرفه ومدير مبيعات فرعه.</summary>
    public void RecordAccountDisabled(Guid userId, Guid? teamId) =>
        Raise(new SalespersonDeactivatedEvent(CompanyId, BranchId, teamId, userId, Code, Name));

    /// <summary>لحق حساب المندوب بفرعه الجديد في الـ ERP (D2): يُنبَّه مدير مبيعات الفرعين ليوزّعه على فريق.</summary>
    public void RecordAccountMoved(Guid userId, Guid fromBranchId) =>
        Raise(new RepBranchMovedEvent(CompanyId, userId, Code, Name, fromBranchId, BranchId));
}

/// <summary>أوقف الـ ERP مندوباً له حساب فعُطّل الحساب (D3).</summary>
public sealed record SalespersonDeactivatedEvent(Guid CompanyId, Guid BranchId, Guid? TeamId, Guid UserId, string Code, string Name) : DomainEvent;

/// <summary>نقل الـ ERP مندوباً إلى فرع آخر وسرى النقل على حسابه (D2).</summary>
public sealed record RepBranchMovedEvent(Guid CompanyId, Guid UserId, string Code, string Name, Guid FromBranchId, Guid ToBranchId) : DomainEvent;
