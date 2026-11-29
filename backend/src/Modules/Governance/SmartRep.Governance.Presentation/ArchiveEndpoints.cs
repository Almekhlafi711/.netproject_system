using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Application.Archive;
using SmartRep.Governance.Domain.Archive;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Governance.Presentation;

public sealed record ArchiveListRequest(
    int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null, ArchiveStatus? Status = null, ArchiveDocumentType? Type = null);

public sealed record EditRequestListRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize, EditRequestStatus? Status = null);

public sealed record RequestEditBody(string Reason, string ProposedChange, string? ProposedTitle);

public sealed record ReviewBody(bool Approve, string? Note);

public sealed record OverrideBody(string Reason, string Impact, string? NewTitle);

/// <summary>
/// نقاط API الأرشيف المؤسسي تحت <c>/api/v1/archive</c>.
/// لاحظ: لا يوجد أي مسار DELETE، فالحذف غير ممكن من الأساس.
/// </summary>
public static class ArchiveEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var archive = api.MapGroup("archive").WithTags("Archive").RequirePermission(Permissions.Archive.Read);

        archive.MapGet("stats", async (IQueryHandler<GetArchiveStatsQuery, ArchiveStats> h, CancellationToken ct) =>
                (await h.Handle(new GetArchiveStatsQuery(), ct)).ToOk())
            .WithName("GetArchiveStats").WithSummary("مؤشرات الأرشيف");

        archive.MapGet("insights", async (int? days, IQueryHandler<GetArchiveInsightsQuery, ArchiveInsights> h, CancellationToken ct) =>
                (await h.Handle(new GetArchiveInsightsQuery(days ?? 14), ct)).ToOk())
            .WithName("GetArchiveInsights").WithSummary("التوزيع حسب النوع والنشاط اليومي وآخر التغييرات (للوحة المعلومات)");

        archive.MapGet("records", async ([AsParameters] ArchiveListRequest r, IQueryHandler<GetArchiveRecordsQuery, PagedResult<ArchiveListItem>> h, CancellationToken ct) =>
                (await h.Handle(new GetArchiveRecordsQuery(new PageRequest(r.Page, r.PageSize, r.Search), r.Status, r.Type), ct)).ToOk())
            .WithName("GetArchiveRecords").WithSummary("قائمة مستندات الأرشيف");

        archive.MapGet("records/{id:guid}", async (Guid id, IQueryHandler<GetArchiveRecordQuery, ArchiveRecordDetail> h, CancellationToken ct) =>
                (await h.Handle(new GetArchiveRecordQuery(id), ct)).ToOk())
            .WithName("GetArchiveRecord").WithSummary("تفاصيل المستند: النسخ والمرفقات وطلب التعديل المعلق");

        archive.MapPost("records", async (CreateArchiveRecordCommand c, ICommandHandler<CreateArchiveRecordCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToCreated(id => $"/api/v1/archive/records/{id}"))
            .RequirePermission(Permissions.Archive.Manage)
            .WithName("CreateArchiveRecord").WithSummary("أرشفة مستند جديد")
            .ProducesValidationProblem();

        // رفع الملفات بصيغة multipart/form-data. نعطّل Antiforgery لأن المصادقة بتوكن في الترويسة لا بـ Cookie،
        // فلا يمكن لموقع آخر تزوير الطلب (هجوم CSRF يعتمد على إرسال المتصفح للـ Cookie تلقائياً)
        archive.MapPost("records/{id:guid}/attachments", async (Guid id, IFormFileCollection files, ICommandHandler<AttachArchiveFilesCommand> h, CancellationToken ct) =>
            {
                var uploaded = new List<UploadedFile>();
                try
                {
                    foreach (var file in files)
                    {
                        uploaded.Add(new UploadedFile(file.FileName, file.OpenReadStream()));
                    }

                    return (await h.Handle(new AttachArchiveFilesCommand(id, uploaded), ct)).ToNoContent();
                }
                finally
                {
                    foreach (var u in uploaded)
                    {
                        await u.Content.DisposeAsync();
                    }
                }
            })
            .RequirePermission(Permissions.Archive.Manage)
            .DisableAntiforgery()
            .WithName("AttachArchiveFiles").WithSummary("إرفاق ملفات (PDF/صور/فيديو) بمستند مفتوح")
            .WithMetadata(new RequestSizeLimitAttribute(60 * 1024 * 1024));

        archive.MapGet("records/{id:guid}/attachments/{attachmentId:guid}", async (Guid id, Guid attachmentId, IQueryHandler<DownloadAttachmentQuery, DownloadedFile> h, CancellationToken ct) =>
            {
                var result = await h.Handle(new DownloadAttachmentQuery(id, attachmentId), ct);
                return result.IsSuccess
                    ? Results.File(result.Value.Content, result.Value.ContentType, result.Value.FileName)
                    : result.ToProblem();
            })
            .WithName("DownloadArchiveAttachment").WithSummary("تنزيل مرفق");

        archive.MapPost("records/{id:guid}/lock", async (Guid id, ICommandHandler<LockArchiveRecordCommand> h, CancellationToken ct) =>
                (await h.Handle(new LockArchiveRecordCommand(id), ct)).ToNoContent())
            .RequirePermission(Permissions.Archive.Manage)
            .WithName("LockArchiveRecord").WithSummary("اعتماد المستند وقفله نهائياً");

        archive.MapPost("records/{id:guid}/edit-requests", async (Guid id, RequestEditBody b, ICommandHandler<RequestArchiveEditCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(new RequestArchiveEditCommand(id, b.Reason, b.ProposedChange, b.ProposedTitle), ct)).ToOk())
            .RequirePermission(Permissions.Archive.Manage)
            .WithName("RequestArchiveEdit").WithSummary("طلب تعديل مستند مقفل");

        archive.MapGet("edit-requests", async ([AsParameters] EditRequestListRequest r, IQueryHandler<GetEditRequestsQuery, PagedResult<EditRequestResponse>> h, CancellationToken ct) =>
                (await h.Handle(new GetEditRequestsQuery(new PageRequest(r.Page, r.PageSize), r.Status), ct)).ToOk())
            .WithName("GetArchiveEditRequests").WithSummary("طلبات تعديل الأرشيف");

        archive.MapPost("edit-requests/{id:guid}/review", async (Guid id, ReviewBody b, ICommandHandler<ReviewArchiveEditCommand> h, CancellationToken ct) =>
                (await h.Handle(new ReviewArchiveEditCommand(id, b.Approve, b.Note), ct)).ToNoContent())
            .RequirePermission(Permissions.Archive.Review)
            .WithName("ReviewArchiveEdit").WithSummary("اعتماد أو رفض طلب تعديل (لا يراجع المستخدم طلبه)");

        archive.MapPost("records/{id:guid}/override", async (Guid id, OverrideBody b, ICommandHandler<OverrideArchiveCommand> h, CancellationToken ct) =>
                (await h.Handle(new OverrideArchiveCommand(id, b.Reason, b.Impact, b.NewTitle), ct)).ToNoContent())
            .RequirePermission(Permissions.Archive.Override)
            .WithName("OverrideArchive").WithSummary("تجاوز قفل المستند (المدير العام، موثق بسبب وأثر)");
    }
}
