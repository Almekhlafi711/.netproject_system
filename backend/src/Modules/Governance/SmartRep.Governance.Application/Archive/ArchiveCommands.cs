using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Files;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.Governance.Domain;
using SmartRep.Governance.Domain.Archive;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Application.Archive;

// ============================================================================
// عمليات الأرشيف: إنشاء ← إرفاق ← اعتماد وقفل ← (طلب تعديل ← مراجعة) أو (تجاوز المدير العام).
// لا توجد عملية حذف في أي مكان من هذه الوحدة.
// ============================================================================

internal static class ActorFactory
{
    public static Actor From(ICurrentUser user) => new(user.UserId, user.FullName ?? "—");
}

// ---------------------------------------------------------------------------

public sealed record CreateArchiveRecordCommand(
    string Title, ArchiveDocumentType DocumentType, string ReferenceNumber, string? Description, Guid? BranchId) : ICommand<Guid>;

internal sealed class CreateArchiveRecordValidator : AbstractValidator<CreateArchiveRecordCommand>
{
    public CreateArchiveRecordValidator()
    {
        RuleFor(c => c.Title).NotEmpty().WithMessage("عنوان المستند مطلوب.").MaximumLength(200);
        RuleFor(c => c.ReferenceNumber).NotEmpty().WithMessage("رقم المرجع مطلوب.").MaximumLength(60);
        RuleFor(c => c.Description).MaximumLength(1000);
        RuleFor(c => c.DocumentType).IsInEnum();
    }
}

internal sealed class CreateArchiveRecordHandler(IGovernanceDbContext db, ICurrentUser currentUser, TimeProvider time)
    : ICommandHandler<CreateArchiveRecordCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateArchiveRecordCommand command, CancellationToken cancellationToken)
    {
        var scope = currentUser.Scope;
        if (scope.CompanyId is not { } companyId)
        {
            return GovernanceErrors.ArchiveNotFound;
        }

        // من نطاقه فرع واحد يؤرشف لفرعه فقط، ولا يستطيع اختيار فرع آخر
        var branchId = scope.Level is ScopeLevel.Company or ScopeLevel.None ? command.BranchId : scope.BranchId;

        var record = ArchiveRecord.Create(
            companyId, branchId, command.Title, command.DocumentType, command.ReferenceNumber, command.Description,
            ActorFactory.From(currentUser), time.GetUtcNow().UtcDateTime);
        db.ArchiveRecords.Add(record);
        await db.SaveChangesAsync(cancellationToken);
        return record.Id;
    }
}

// ---------------------------------------------------------------------------

public sealed record AttachArchiveFilesCommand(Guid RecordId, IReadOnlyList<UploadedFile> Files) : ICommand;

internal sealed class AttachArchiveFilesValidator : AbstractValidator<AttachArchiveFilesCommand>
{
    public AttachArchiveFilesValidator()
    {
        RuleFor(c => c.Files).NotEmpty().WithMessage("اختر ملفاً واحداً على الأقل.")
            .Must(f => f.Count <= 10).WithMessage("الحد الأعلى 10 ملفات في المرة الواحدة.");
        RuleForEach(c => c.Files).Must(f => f.FileName.Length <= 200).WithMessage("اسم الملف طويل جداً.");
    }
}

internal sealed class AttachArchiveFilesHandler(IGovernanceDbContext db, IFileStorage storage, ICurrentUser currentUser, TimeProvider time)
    : ICommandHandler<AttachArchiveFilesCommand>
{
    public async Task<Result> Handle(AttachArchiveFilesCommand command, CancellationToken cancellationToken)
    {
        var record = await db.ArchiveRecords.Include(r => r.Attachments).FirstOrDefaultAsync(r => r.Id == command.RecordId, cancellationToken);
        if (record is null)
        {
            return Result.Failure(GovernanceErrors.ArchiveNotFound);
        }

        if (record.IsLocked)
        {
            return Result.Failure(GovernanceErrors.ArchiveLocked);
        }

        // نفحص كل الملفات أولاً، فلا يُحفظ أي ملف إن كان أحدها مرفوضاً
        var checks = new List<(UploadedFile File, string ContentType)>();
        foreach (var file in command.Files)
        {
            var check = await storage.InspectAsync(file.Content, file.FileName, cancellationToken);
            if (!check.IsValid)
            {
                return Result.Failure(GovernanceErrors.InvalidFile(file.FileName, check.Reason!));
            }

            checks.Add((file, check.ContentType!));
        }

        var saved = new List<NewAttachment>();
        foreach (var (file, contentType) in checks)
        {
            var stored = await storage.SaveAsync(file.Content, contentType, "archive", cancellationToken);
            saved.Add(new NewAttachment(Path.GetFileName(file.FileName), contentType, stored.SizeBytes, stored.StorageKey, stored.Sha256));
        }

        var result = record.AddAttachments(saved, ActorFactory.From(currentUser), time.GetUtcNow().UtcDateTime);
        if (result.IsFailure)
        {
            return result;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ---------------------------------------------------------------------------

public sealed record LockArchiveRecordCommand(Guid RecordId) : ICommand;

internal sealed class LockArchiveRecordHandler(IGovernanceDbContext db, ICurrentUser currentUser, TimeProvider time)
    : ICommandHandler<LockArchiveRecordCommand>
{
    public async Task<Result> Handle(LockArchiveRecordCommand command, CancellationToken cancellationToken)
    {
        var record = await db.ArchiveRecords.FirstOrDefaultAsync(r => r.Id == command.RecordId, cancellationToken);
        if (record is null)
        {
            return Result.Failure(GovernanceErrors.ArchiveNotFound);
        }

        var result = record.Lock(ActorFactory.From(currentUser), time.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

// ---------------------------------------------------------------------------

public sealed record RequestArchiveEditCommand(Guid RecordId, string Reason, string ProposedChange, string? ProposedTitle) : ICommand<Guid>;

internal sealed class RequestArchiveEditValidator : AbstractValidator<RequestArchiveEditCommand>
{
    public RequestArchiveEditValidator()
    {
        RuleFor(c => c.Reason).NotEmpty().WithMessage("سبب التعديل مطلوب.").MaximumLength(500);
        RuleFor(c => c.ProposedChange).NotEmpty().WithMessage("وصف التعديل المقترح مطلوب.").MaximumLength(1000);
        RuleFor(c => c.ProposedTitle).MaximumLength(200);
    }
}

internal sealed class RequestArchiveEditHandler(IGovernanceDbContext db, ICurrentUser currentUser, TimeProvider time)
    : ICommandHandler<RequestArchiveEditCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestArchiveEditCommand command, CancellationToken cancellationToken)
    {
        var record = await db.ArchiveRecords.AsNoTracking().FirstOrDefaultAsync(r => r.Id == command.RecordId, cancellationToken);
        if (record is null)
        {
            return GovernanceErrors.ArchiveNotFound;
        }

        if (!record.IsLocked)
        {
            return GovernanceErrors.ArchiveNotLocked;
        }

        if (await db.ArchiveEditRequests.AnyAsync(e => e.RecordId == record.Id && e.Status == EditRequestStatus.Pending, cancellationToken))
        {
            return GovernanceErrors.PendingRequestExists;
        }

        var request = ArchiveEditRequest.Submit(
            record, ActorFactory.From(currentUser), command.Reason, command.ProposedChange, command.ProposedTitle, time.GetUtcNow().UtcDateTime);
        db.ArchiveEditRequests.Add(request);
        await db.SaveChangesAsync(cancellationToken);
        return request.Id;
    }
}

// ---------------------------------------------------------------------------

public sealed record ReviewArchiveEditCommand(Guid RequestId, bool Approve, string? Note) : ICommand;

internal sealed class ReviewArchiveEditHandler(IGovernanceDbContext db, ICurrentUser currentUser, TimeProvider time)
    : ICommandHandler<ReviewArchiveEditCommand>
{
    public async Task<Result> Handle(ReviewArchiveEditCommand command, CancellationToken cancellationToken)
    {
        var request = await db.ArchiveEditRequests.FirstOrDefaultAsync(e => e.Id == command.RequestId, cancellationToken);

        // السجل يُحمَّل عبر مرشح النطاق: من لا يرى السجل لا يراجع طلبه
        var record = request is null
            ? null
            : await db.ArchiveRecords.FirstOrDefaultAsync(r => r.Id == request.RecordId, cancellationToken);
        if (request is null || record is null)
        {
            return Result.Failure(GovernanceErrors.EditRequestNotFound);
        }

        var actor = ActorFactory.From(currentUser);
        var now = time.GetUtcNow().UtcDateTime;
        var reviewed = request.Review(command.Approve, actor, command.Note, now);
        if (reviewed.IsFailure)
        {
            return reviewed;
        }

        if (command.Approve)
        {
            record.ApplyApprovedChange(request.ProposedChange, request.ProposedTitle, actor, now);
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ---------------------------------------------------------------------------

public sealed record OverrideArchiveCommand(Guid RecordId, string Reason, string Impact, string? NewTitle) : ICommand;

internal sealed class OverrideArchiveHandler(IGovernanceDbContext db, ICurrentUser currentUser, TimeProvider time)
    : ICommandHandler<OverrideArchiveCommand>
{
    public async Task<Result> Handle(OverrideArchiveCommand command, CancellationToken cancellationToken)
    {
        var record = await db.ArchiveRecords.FirstOrDefaultAsync(r => r.Id == command.RecordId, cancellationToken);
        if (record is null)
        {
            return Result.Failure(GovernanceErrors.ArchiveNotFound);
        }

        var actor = ActorFactory.From(currentUser);
        var now = time.GetUtcNow().UtcDateTime;
        var result = record.Override(command.Reason, command.Impact, command.NewTitle, actor, now);
        if (result.IsFailure)
        {
            return result;
        }

        // أي طلب تعديل معلق على السجل يُعتبر منفذاً عبر التجاوز
        var pending = await db.ArchiveEditRequests
            .Where(e => e.RecordId == record.Id && e.Status == EditRequestStatus.Pending)
            .ToListAsync(cancellationToken);
        pending.ForEach(e => e.FulfilledByOverride(actor, now));

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
