namespace SmartRep.Organization.Application.Branches;

/// <summary>
/// ما يُعاد للواجهات عن الفرع. نعيد DTO لا الكيان نفسه حتى لا تتسرب حقول داخلية
/// (مثل RowVersion أو حقول الحذف) ولا يتغير شكل الـ API إذا تغير الكيان.
/// </summary>
public sealed record BranchResponse(
    Guid Id,
    string Code,
    string Name,
    string? City,
    string? Address,
    string? Phone,
    bool IsActive,
    DateTime CreatedAtUtc);
