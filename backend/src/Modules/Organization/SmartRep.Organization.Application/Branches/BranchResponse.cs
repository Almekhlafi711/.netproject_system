namespace SmartRep.Organization.Application.Branches;

/// <summary>
/// ما يُعاد للواجهات عن الفرع (نسخة قراءة من الـ ERP، ADR-0007). نعيد DTO لا الكيان نفسه حتى لا تتسرب حقول داخلية
/// (مثل RowVersion أو حقول الحذف) ولا يتغير شكل الـ API إذا تغير الكيان. <see cref="SourceSystem"/> الفارغ = فرع محلي
/// لم يقابله فرع في الـ ERP بعد.
/// </summary>
public sealed record BranchResponse(
    Guid Id,
    string Code,
    string Name,
    string? City,
    string? Address,
    string? Phone,
    string? CostCenterCode,
    bool IsActive,
    string? SourceSystem,
    DateTime? SyncedAtUtc,
    DateTime CreatedAtUtc);
