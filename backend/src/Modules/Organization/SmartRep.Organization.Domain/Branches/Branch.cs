using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Results;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Organization.Domain.Branches;

/// <summary>
/// الفرع (FR-01). وحدة النطاق لمدير المبيعات: يرى بيانات فرعه فقط (الجدول 3-1).
/// رمز الفرع يدخل في الترقيم الرسمي للمستندات (مثل INV-B01-2026-000123).
/// </summary>
public sealed class Branch : AuditableAggregateRoot
{
    private Branch(Guid id, Guid companyId, string code, string name, string? city, string? address, string? phone)
        : base(id)
    {
        CompanyId = companyId;
        Code = code;
        Name = name;
        City = city;
        Address = address;
        Phone = phone;
        IsActive = true;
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

    public bool IsActive { get; private set; }

    public static Branch Create(Guid companyId, string code, string name, string? city, string? address, string? phone)
    {
        var branch = new Branch(
            SequentialGuid.New(), companyId, CodeFormat.Normalize(code), name.Trim(), city?.Trim(), address?.Trim(), phone?.Trim());

        // حدث يمكن أن تستمع له وحدات أخرى لاحقاً (مثل إنشاء مستودع افتراضي للفرع)
        branch.Raise(new BranchCreatedDomainEvent(branch.Id, branch.CompanyId, branch.Code));
        return branch;
    }

    public void Update(string name, string? city, string? address, string? phone)
    {
        Name = name.Trim();
        City = city?.Trim();
        Address = address?.Trim();
        Phone = phone?.Trim();
    }

    /// <summary>
    /// إيقاف الفرع بدل حذفه، لأن تاريخ عملياته يجب أن يبقى متاحاً للتحليل.
    /// </summary>
    /// <param name="hasActiveChildren">هل يحتوي مناطق أو فرقاً نشطة؟ يحسبها المعالج من القاعدة.</param>
    public Result Deactivate(bool hasActiveChildren)
    {
        if (!IsActive)
        {
            return Result.Failure(OrganizationErrors.AlreadyInactive);
        }

        if (hasActiveChildren)
        {
            return Result.Failure(OrganizationErrors.BranchHasActiveChildren);
        }

        IsActive = false;
        return Result.Success();
    }

    public void Activate() => IsActive = true;
}

public sealed record BranchCreatedDomainEvent(Guid BranchId, Guid CompanyId, string Code) : DomainEvent;
