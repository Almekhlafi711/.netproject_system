namespace SmartRep.Organization.Application.Teams;

// فرق المبيعات (FR-01): إنشاؤها وتعديلها وإيقافها. توزيع الأعضاء وتكليف المشرفين في شاشة توزيع الفرق (وحدة الهوية).

public sealed record TeamResponse(
    Guid Id, Guid BranchId, string BranchName, Guid? TerritoryId, string? TerritoryName, string Code, string Name,
    Guid? SupervisorUserId, string? SupervisorName, int RepsCount, bool IsActive);
