namespace SmartRep.Organization.Application.Territories;

// المناطق البيعية داخل الفروع (FR-01).

public sealed record TerritoryResponse(Guid Id, Guid BranchId, string BranchName, string Code, string Name, string? Description, bool IsActive);
