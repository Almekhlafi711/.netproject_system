namespace SmartRep.Governance.Application.Archive;

public sealed record ArchiveListItem(
    Guid Id,
    string Title,
    string DocumentType,
    string ReferenceNumber,
    string Status,
    int CurrentVersion,
    int AttachmentsCount,
    string CreatedByName,
    DateTime CreatedAtUtc,
    DateTime? ModifiedAtUtc);

public sealed record ArchiveStats(int Total, int Locked, int Versions, int PendingRequests);

public sealed record ArchiveVersionResponse(int Version, string Title, string Status, string Reason, string ByName, DateTime AtUtc, bool IsOverride);

public sealed record ArchiveAttachmentResponse(Guid Id, string FileName, string ContentType, long SizeBytes, string Sha256, string UploadedByName, DateTime UploadedAtUtc, int AddedInVersion);

public sealed record ArchiveRecordDetail(
    Guid Id,
    string Title,
    string DocumentType,
    string ReferenceNumber,
    string? Description,
    string Status,
    int CurrentVersion,
    string? LastReason,
    DateTime CreatedAtUtc,
    IReadOnlyList<ArchiveVersionResponse> Versions,
    IReadOnlyList<ArchiveAttachmentResponse> Attachments,
    EditRequestResponse? PendingRequest);

public sealed record EditRequestResponse(
    Guid Id,
    Guid RecordId,
    string RecordTitle,
    string RequestedByName,
    DateTime RequestedAtUtc,
    string Reason,
    string ProposedChange,
    string? ProposedTitle,
    string Status,
    string? ReviewedByName,
    DateTime? ReviewedAtUtc,
    string? ReviewNote,

    // هل يستطيع المستخدم الحالي مراجعته؟ (لديه الصلاحية وليس مقدّم الطلب - BR-02)
    bool CanReview);

/// <summary>ملف مرفوع من الواجهة: الاسم الأصلي والمحتوى فقط (النوع يُستنتج من المحتوى لا مما يدّعيه المتصفح).</summary>
public sealed record UploadedFile(string FileName, Stream Content);

public sealed record DownloadedFile(Stream Content, string FileName, string ContentType);
