using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Field.Application.Finance;
using SmartRep.Field.Domain.Finance;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;

namespace SmartRep.Field.Presentation;

/// <summary>
/// مالية الميدان تحت <c>/api/v1/field</c>: المصروفات (UC-20)، الإغلاق اليومي (UC-19)، العهد (UC-22).
/// رفع المرفقات بصيغة multipart؛ Antiforgery معطّل لأن المصادقة بتوكن في الترويسة لا بـ Cookie.
/// </summary>
public static class FieldFinanceEndpoints
{
    private const long MaxUpload = 15 * 1024 * 1024;

    public static void Map(IEndpointRouteBuilder api)
    {
        var field = api.MapGroup("field").WithTags("Field - Finance");

        // ---------- المصروفات ----------
        field.MapPost("me/expenses", async (HttpRequest request, ICommandHandler<RecordExpenseCommand, ExpenseResult> h, CancellationToken ct) =>
            {
                var form = await request.ReadFormAsync(ct);
                var file = form.Files.Count > 0 ? form.Files[0] : null;
                await using var stream = file?.OpenReadStream();
                var command = new RecordExpenseCommand(
                    Enum.TryParse<ExpenseCategory>(form["category"], out var category) ? category : ExpenseCategory.Other,
                    decimal.TryParse(form["amount"], NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) ? amount : 0,
                    form["description"].ToString(),
                    file is null ? null : new UploadedFieldFile(file.FileName, stream!));
                return (await h.Handle(command, ct)).ToOk();
            })
            .RequirePermission(Permissions.Field.ExpensesCreate).DisableAntiforgery().WithMetadata(new RequestSizeLimitAttribute(MaxUpload))
            .WithSummary("تسجيل مصروف رحلة بمستند (فوق حد السياسة يدخل الاعتماد)");

        field.MapGet("expenses", async (DateOnly? from, DateOnly? to, ExpenseStatus? status, Guid? repId, IQueryHandler<GetExpensesQuery, ExpenseList> h, CancellationToken ct) =>
                (await h.Handle(new GetExpensesQuery(from, to, status, repId), ct)).ToOk())
            .RequireAnyPermission(Permissions.Field.ExpensesCreate, Permissions.Field.TrackingRead, Permissions.Governance.ApprovalsDecide)
            .WithSummary("المصروفات ضمن النطاق مع إجماليها حسب الفئة");

        // ---------- الإغلاق اليومي ----------
        field.MapGet("me/closing", async (IQueryHandler<GetClosingPreviewQuery, ClosingPreview> h, CancellationToken ct) => (await h.Handle(new GetClosingPreviewQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Field.Execute).WithSummary("معاينة الإغلاق: المتوقع من النظام والعوائق والتسامح");
        field.MapPost("me/closing", async (SubmitClosingCommand c, ICommandHandler<SubmitClosingCommand, ClosingResult> h, CancellationToken ct) => (await h.Handle(c, ct)).ToOk())
            .RequirePermission(Permissions.Field.Execute).WithSummary("تقديم الإغلاق اليومي بالنقد الفعلي (ضمن التسامح يُقفل فوراً)");
        field.MapGet("closings", async (DateOnly? from, DateOnly? to, ClosingStatus? status, IQueryHandler<GetClosingsQuery, IReadOnlyList<ClosingView>> h, CancellationToken ct) =>
                (await h.Handle(new GetClosingsQuery(from, to, status), ct)).ToOk())
            .RequireAnyPermission(Permissions.Field.TrackingRead, Permissions.Governance.ApprovalsDecide).WithSummary("الإغلاقات اليومية وفروقها");

        // ---------- العهد ----------
        field.MapGet("custodies", async (CustodyStatus? status, IQueryHandler<GetCustodiesQuery, IReadOnlyList<CustodyView>> h, CancellationToken ct) =>
                (await h.Handle(new GetCustodiesQuery(status), ct)).ToOk())
            .RequireAnyPermission(Permissions.Field.CustodyRequest, Permissions.Field.CustodyManage, Permissions.Governance.ApprovalsDecide).WithSummary("العهد ودورة حياتها");
        field.MapPost("custodies", async (RequestCustodyCommand c, ICommandHandler<RequestCustodyCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToCreated(id => $"/api/v1/field/custodies/{id}"))
            .RequirePermission(Permissions.Field.CustodyRequest).WithSummary("طلب عهدة (يدخل دورة الاعتماد)");
        field.MapPost("custodies/{id:guid}/deliver", async (Guid id, HttpRequest request, ICommandHandler<DeliverCustodyCommand> h, CancellationToken ct) =>
            {
                var form = request.HasFormContentType ? await request.ReadFormAsync(ct) : null;
                var file = form?.Files.Count > 0 ? form.Files[0] : null;
                await using var stream = file?.OpenReadStream();
                return (await h.Handle(new DeliverCustodyCommand(id, file is null ? null : new UploadedFieldFile(file.FileName, stream!)), ct)).ToNoContent();
            })
            .RequirePermission(Permissions.Field.CustodyManage).DisableAntiforgery().WithMetadata(new RequestSizeLimitAttribute(MaxUpload))
            .WithSummary("تسليم العهدة بمحضر موقّع");
        field.MapPost("custodies/{id:guid}/settle", async (Guid id, HttpRequest request, ICommandHandler<SettleCustodyCommand> h, CancellationToken ct) =>
            {
                var form = await request.ReadFormAsync(ct);
                var file = form.Files.Count > 0 ? form.Files[0] : null;
                await using var stream = file?.OpenReadStream();
                var command = new SettleCustodyCommand(
                    id, decimal.TryParse(form["settledAmount"], NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) ? amount : 0,
                    form["note"].ToString(), file is null ? null : new UploadedFieldFile(file.FileName, stream!));
                return (await h.Handle(command, ct)).ToNoContent();
            })
            .RequirePermission(Permissions.Field.CustodyManage).DisableAntiforgery().WithMetadata(new RequestSizeLimitAttribute(MaxUpload))
            .WithSummary("تسوية العهدة: إرجاع الأصل أو تصفية السلفة بمستند");

        field.MapGet("attachments/{kind}/{id:guid}", async (FieldAttachmentKind kind, Guid id, IQueryHandler<DownloadFieldAttachmentQuery, FieldDownload> h, CancellationToken ct) =>
            {
                var result = await h.Handle(new DownloadFieldAttachmentQuery(kind, id), ct);
                return result.IsSuccess ? Results.File(result.Value.Content, result.Value.ContentType, result.Value.FileName) : result.ToProblem();
            })
            .RequireAuthorization().WithSummary("تنزيل مرفق مصروف أو محضر عهدة (ضمن نطاقك)");
    }
}
