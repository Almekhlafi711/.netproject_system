using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Auditing;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.Governance.Domain.Archive;
using SmartRep.Governance.Domain.Policies;

namespace SmartRep.Governance.Application.Abstractions;

public interface IGovernanceDbContext : IUnitOfWork
{
    DbSet<SystemPolicy> SystemPolicies { get; }

    DbSet<AuditEntry> AuditEntries { get; }

    DbSet<ArchiveRecord> ArchiveRecords { get; }

    DbSet<ArchiveEditRequest> ArchiveEditRequests { get; }

    DbSet<ArchiveVersion> ArchiveVersions { get; }

    DbSet<ArchiveAttachment> ArchiveAttachments { get; }

    DbSet<ApprovalRequest> ApprovalRequests { get; }
}

/// <summary>يُستدعى بعد تعديل أي سياسة لإبطال نسختها المخزنة مؤقتاً فتُقرأ القيمة الجديدة فوراً.</summary>
public interface IPolicyCacheInvalidator
{
    Task InvalidateAsync(string key, CancellationToken cancellationToken);
}
