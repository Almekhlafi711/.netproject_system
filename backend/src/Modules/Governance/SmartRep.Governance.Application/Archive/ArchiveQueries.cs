using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Files;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.Governance.Domain;
using SmartRep.Governance.Domain.Archive;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Application.Archive;

// ============================================================================
// قراءة الأرشيف. كل الاستعلامات تمر بمرشح نطاق الشركة/الفرع المعرّف في GovernanceDbContext.
// ============================================================================

public sealed record GetArchiveRecordsQuery(PageRequest Page, ArchiveStatus? Status, ArchiveDocumentType? Type)
    : IQuery<PagedResult<ArchiveListItem>>;

internal sealed class GetArchiveRecordsHandler(IGovernanceDbContext db)
    : IQueryHandler<GetArchiveRecordsQuery, PagedResult<ArchiveListItem>>
{
    public async Task<Result<PagedResult<ArchiveListItem>>> Handle(GetArchiveRecordsQuery query, CancellationToken cancellationToken)
    {
        var records = db.ArchiveRecords.AsNoTracking();
        if (query.Status is { } status)
        {
            records = records.Where(r => r.Status == status);
        }

        if (query.Type is { } type)
        {
            records = records.Where(r => r.DocumentType == type);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            records = records.Where(r => r.Title.Contains(term) || r.ReferenceNumber.Contains(term));
        }

        var total = await records.CountAsync(cancellationToken);
        var items = await records
            .OrderByDescending(r => r.ModifiedAtUtc ?? r.CreatedAtUtc)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .Select(r => new ArchiveListItem(
                r.Id,
                r.Title,
                r.DocumentType.ToString(),
                r.ReferenceNumber,
                r.Status.ToString(),
                r.CurrentVersion,
                r.Attachments.Count,
                r.Versions.OrderBy(v => v.Version).Select(v => v.ByName).FirstOrDefault() ?? "—",
                r.CreatedAtUtc,
                r.ModifiedAtUtc))
            .ToListAsync(cancellationToken);

        return new PagedResult<ArchiveListItem>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}

public sealed record GetArchiveStatsQuery : IQuery<ArchiveStats>;

internal sealed class GetArchiveStatsHandler(IGovernanceDbContext db) : IQueryHandler<GetArchiveStatsQuery, ArchiveStats>
{
    public async Task<Result<ArchiveStats>> Handle(GetArchiveStatsQuery query, CancellationToken cancellationToken)
    {
        var records = db.ArchiveRecords.AsNoTracking();
        var total = await records.CountAsync(cancellationToken);
        var locked = await records.CountAsync(r => r.Status == ArchiveStatus.Locked, cancellationToken);
        var versions = await records.SumAsync(r => r.CurrentVersion, cancellationToken);
        var pending = await db.ArchiveEditRequests.AsNoTracking()
            .CountAsync(e => e.Status == EditRequestStatus.Pending && records.Any(r => r.Id == e.RecordId), cancellationToken);
        return new ArchiveStats(total, locked, versions, pending);
    }
}

public sealed record GetArchiveRecordQuery(Guid Id) : IQuery<ArchiveRecordDetail>;

internal sealed class GetArchiveRecordHandler(IGovernanceDbContext db, ICurrentUser currentUser)
    : IQueryHandler<GetArchiveRecordQuery, ArchiveRecordDetail>
{
    public async Task<Result<ArchiveRecordDetail>> Handle(GetArchiveRecordQuery query, CancellationToken cancellationToken)
    {
        var record = await db.ArchiveRecords.AsNoTracking()
            .Include(r => r.Versions)
            .Include(r => r.Attachments)
            .FirstOrDefaultAsync(r => r.Id == query.Id, cancellationToken);
        if (record is null)
        {
            return GovernanceErrors.ArchiveNotFound;
        }

        var pending = await db.ArchiveEditRequests.AsNoTracking()
            .Where(e => e.RecordId == record.Id && e.Status == EditRequestStatus.Pending)
            .FirstOrDefaultAsync(cancellationToken);

        return new ArchiveRecordDetail(
            record.Id,
            record.Title,
            record.DocumentType.ToString(),
            record.ReferenceNumber,
            record.Description,
            record.Status.ToString(),
            record.CurrentVersion,
            record.LastReason,
            record.CreatedAtUtc,
            record.Versions.OrderByDescending(v => v.Version)
                .Select(v => new ArchiveVersionResponse(v.Version, v.Title, v.Status.ToString(), v.Reason, v.ByName, v.AtUtc, v.IsOverride))
                .ToList(),
            record.Attachments.OrderBy(a => a.UploadedAtUtc)
                .Select(a => new ArchiveAttachmentResponse(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.Sha256, a.UploadedByName, a.UploadedAtUtc, a.AddedInVersion))
                .ToList(),
            pending is null ? null : EditRequestMapper.ToResponse(pending, currentUser));
    }
}

public sealed record GetEditRequestsQuery(PageRequest Page, EditRequestStatus? Status) : IQuery<PagedResult<EditRequestResponse>>;

internal sealed class GetEditRequestsHandler(IGovernanceDbContext db, ICurrentUser currentUser)
    : IQueryHandler<GetEditRequestsQuery, PagedResult<EditRequestResponse>>
{
    public async Task<Result<PagedResult<EditRequestResponse>>> Handle(GetEditRequestsQuery query, CancellationToken cancellationToken)
    {
        // نطاق الطلبات = نطاق السجلات التي تخصها
        var visibleRecords = db.ArchiveRecords.AsNoTracking().Select(r => r.Id);
        var requests = db.ArchiveEditRequests.AsNoTracking().Where(e => visibleRecords.Contains(e.RecordId));
        if (query.Status is { } status)
        {
            requests = requests.Where(e => e.Status == status);
        }

        var total = await requests.CountAsync(cancellationToken);
        var page = await requests
            .OrderBy(e => e.Status)
            .ThenByDescending(e => e.RequestedAtUtc)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .ToListAsync(cancellationToken);

        var items = page.Select(e => EditRequestMapper.ToResponse(e, currentUser)).ToList();
        return new PagedResult<EditRequestResponse>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}

internal static class EditRequestMapper
{
    public static EditRequestResponse ToResponse(ArchiveEditRequest e, ICurrentUser currentUser) => new(
        e.Id, e.RecordId, e.RecordTitle, e.RequestedByName, e.RequestedAtUtc, e.Reason, e.ProposedChange, e.ProposedTitle,
        e.Status.ToString(), e.ReviewedByName, e.ReviewedAtUtc, e.ReviewNote,
        e.Status == EditRequestStatus.Pending
        && e.RequestedBy != currentUser.UserId
        && currentUser.HasPermission(Permissions.Archive.Review));
}

/// <summary>تنزيل مرفق. السجل يجب أن يكون ضمن نطاق المستخدم، فلا يكفي معرفة رقم المرفق لتنزيله.</summary>
public sealed record DownloadAttachmentQuery(Guid RecordId, Guid AttachmentId) : IQuery<DownloadedFile>;

internal sealed class DownloadAttachmentHandler(IGovernanceDbContext db, IFileStorage storage)
    : IQueryHandler<DownloadAttachmentQuery, DownloadedFile>
{
    public async Task<Result<DownloadedFile>> Handle(DownloadAttachmentQuery query, CancellationToken cancellationToken)
    {
        // الربط مع السجل (لا مع المرفق وحده) يطبّق مرشح النطاق على السجل الأب
        var attachment = await (
            from r in db.ArchiveRecords.AsNoTracking()
            where r.Id == query.RecordId
            from a in r.Attachments
            where a.Id == query.AttachmentId
            select new { a.StorageKey, a.FileName, a.ContentType }).FirstOrDefaultAsync(cancellationToken);

        if (attachment is null)
        {
            return GovernanceErrors.ArchiveNotFound;
        }

        var stream = await storage.OpenReadAsync(attachment.StorageKey, cancellationToken);
        return stream is null
            ? GovernanceErrors.ArchiveNotFound
            : new DownloadedFile(stream, attachment.FileName, attachment.ContentType);
    }
}
