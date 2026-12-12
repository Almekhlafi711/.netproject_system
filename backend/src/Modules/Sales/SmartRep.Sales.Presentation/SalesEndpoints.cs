using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.Sales.Application.Invoices;
using SmartRep.Sales.Application.Overview;
using SmartRep.Sales.Application.Receipts;
using SmartRep.Sales.Application.Returns;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Receipts;
using SmartRep.Sales.Domain.Returns;

namespace SmartRep.Sales.Presentation;

public sealed record CreditNoteRequest(decimal Amount, string Reason);

public sealed record CreditNoteListRequest(string? Search, DateOnly? From, DateOnly? To, int? Page, int? PageSize, string? Source);

public sealed record InvoiceListRequest(
    int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null, InvoiceStatus? Status = null, PaymentType? Payment = null,
    Settlement? Settlement = null, Guid? CustomerId = null, Guid? RepId = null, DateOnly? From = null, DateOnly? To = null);

public sealed record ReceiptListRequest(
    int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null, PaymentMethod? Method = null, Guid? CustomerId = null,
    bool IncludeAutomatic = false, DateOnly? From = null, DateOnly? To = null);

public sealed record DecisionBody(string? Note);

public sealed record SalesReasonBody(string Reason);

/// <summary>
/// نقاط API وحدة المبيعات تحت <c>/api/v1/sales</c>. عمليات الترحيل تشترط ترويسة Idempotency-Key (NFR-12):
/// إعادة إرسال «ترحيل الفاتورة» بعد انقطاع الشبكة تعيد النتيجة الأولى ولا تنشئ فاتورة مكررة.
/// </summary>
public static class SalesEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var sales = api.MapGroup("sales").WithTags("Sales");

        sales.MapGet("overview", async (DateOnly? from, DateOnly? to, IQueryHandler<GetSalesOverviewQuery, SalesOverview> h, CancellationToken ct) =>
                (await h.Handle(new GetSalesOverviewQuery(from, to), ct)).ToOk())
            .RequirePermission(Permissions.Sales.Read).WithSummary("لوحة المبيعات: المبيعات والهامش والتحصيل والذمم والترتيب");

        sales.MapGet("me/today", async (IQueryHandler<GetMySalesDayQuery, MySalesDay> h, CancellationToken ct) => (await h.Handle(new GetMySalesDayQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Sales.InvoiceCreate).WithSummary("يوم المندوب: مبيعاته وتحصيله ونقديته والمعلّق");

        sales.MapGet("sell-catalog/{customerId:guid}", async (Guid customerId, IQueryHandler<GetSellCatalogQuery, SellCatalog> h, CancellationToken ct) =>
                (await h.Handle(new GetSellCatalogQuery(customerId), ct)).ToOk())
            .RequirePermission(Permissions.Sales.InvoiceCreate).WithSummary("كتالوج البيع للعميل: الأسعار والخصومات ورصيد السيارة وحالته الائتمانية");

        sales.MapPost("quote", async (QuoteInvoiceQuery q, IQueryHandler<QuoteInvoiceQuery, InvoiceQuote> h, CancellationToken ct) => (await h.Handle(q, ct)).ToOk())
            .RequirePermission(Permissions.Sales.InvoiceCreate).WithSummary("تسعير لحظي للسلة دون حفظ (نفس محرك الترحيل)");

        // ---------- الفواتير ----------
        var invoices = sales.MapGroup("invoices");
        invoices.MapGet("", async ([AsParameters] InvoiceListRequest r, IQueryHandler<GetInvoicesQuery, InvoiceList> h, CancellationToken ct) =>
                (await h.Handle(new GetInvoicesQuery(new PageRequest(r.Page, r.PageSize, r.Search), r.Status, r.Payment, r.Settlement, r.CustomerId, r.RepId, r.From, r.To), ct)).ToOk())
            .RequirePermission(Permissions.Sales.Read).WithSummary("الفواتير مع إجماليات المبالغ والأرصدة والمتأخر");
        invoices.MapGet("pending", async (IQueryHandler<GetPendingInvoicesQuery, IReadOnlyList<PendingInvoice>> h, CancellationToken ct) =>
                (await h.Handle(new GetPendingInvoicesQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Sales.Read).WithSummary("فواتير بانتظار الاعتماد (تجاوز الحد الائتماني أو الخصم)");
        invoices.MapGet("{id:guid}", async (Guid id, IQueryHandler<GetInvoiceQuery, InvoiceDetail> h, CancellationToken ct) => (await h.Handle(new GetInvoiceQuery(id), ct)).ToOk())
            .RequirePermission(Permissions.Sales.Read).WithSummary("الفاتورة كاملة مع سجل التسديد والمرتجعات");
        invoices.MapPost("", async (CreateInvoiceCommand c, ICommandHandler<CreateInvoiceCommand, InvoiceResult> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToCreated(r => $"/api/v1/sales/invoices/{r.Id}"))
            .RequirePermission(Permissions.Sales.InvoiceCreate).AddEndpointFilter<IdempotencyFilter>().WithMetadata(DocumentIdentityMetadata.Instance)
            .WithSummary("البيع الميداني: ترحيل فوري برقم رسمي، أو إيقاف بانتظار الاعتماد (BR-06)");
        invoices.MapPost("{id:guid}/approve", async (Guid id, DecisionBody b, ICommandHandler<ApproveInvoiceCommand, DecisionResult> h, CancellationToken ct) =>
                (await h.Handle(new ApproveInvoiceCommand(id, b.Note), ct)).ToOk())
            .RequirePermission(Permissions.Governance.ApprovalsDecide).WithSummary("اعتماد الفاتورة المعلّقة وترحيلها (BR-02)");
        invoices.MapPost("{id:guid}/reject", async (Guid id, SalesReasonBody b, ICommandHandler<RejectInvoiceCommand, DecisionResult> h, CancellationToken ct) =>
                (await h.Handle(new RejectInvoiceCommand(id, b.Reason), ct)).ToOk())
            .RequirePermission(Permissions.Governance.ApprovalsDecide).WithSummary("رفض الفاتورة المعلّقة: تُلغى دون أثر");
        invoices.MapPost("{id:guid}/cancel", async (Guid id, ICommandHandler<CancelInvoiceCommand> h, CancellationToken ct) =>
                (await h.Handle(new CancelInvoiceCommand(id), ct)).ToNoContent())
            .RequirePermission(Permissions.Sales.InvoiceCreate).WithSummary("إلغاء فاتورتي قبل اعتمادها (FR-12)");

        // ---------- الإشعارات الدائنة (UC-13، BR-07) ----------
        invoices.MapPost("{id:guid}/credit-notes", async (Guid id, CreditNoteRequest b, ICommandHandler<IssueCreditNoteCommand, CreditNoteResult> h, CancellationToken ct) =>
                (await h.Handle(new IssueCreditNoteCommand(id, b.Amount, b.Reason), ct)).ToOk())
            .RequirePermission(Permissions.Sales.CreditNoteIssue)
            .WithSummary("إشعار دائن على فاتورة مرحّلة: تصحيح مالي بسببه، يُخصم من رصيدها والزائد رصيد دائن للعميل");
        sales.MapGet("credit-notes", async ([AsParameters] CreditNoteListRequest r, IQueryHandler<GetCreditNotesQuery, CreditNoteList> h, CancellationToken ct) =>
                (await h.Handle(new GetCreditNotesQuery(r.Search, r.From, r.To, r.Page ?? 1, r.PageSize ?? 25, r.Source), ct)).ToOk())
            .RequirePermission(Permissions.Sales.Read)
            .WithSummary("الإشعارات الدائنة: المستقلة (تصحيح) والناتجة عن مرتجعات");

        // ---------- التحصيل والذمم ----------
        var receipts = sales.MapGroup("receipts");
        receipts.MapGet("", async ([AsParameters] ReceiptListRequest r, IQueryHandler<GetReceiptsQuery, ReceiptList> h, CancellationToken ct) =>
                (await h.Handle(new GetReceiptsQuery(new PageRequest(r.Page, r.PageSize, r.Search), r.Method, r.CustomerId, r.IncludeAutomatic, r.From, r.To), ct)).ToOk())
            .RequirePermission(Permissions.Sales.Read).WithSummary("سندات القبض");
        receipts.MapGet("{id:guid}", async (Guid id, IQueryHandler<GetReceiptQuery, ReceiptDetail> h, CancellationToken ct) => (await h.Handle(new GetReceiptQuery(id), ct)).ToOk())
            .RequirePermission(Permissions.Sales.Read).WithSummary("سند القبض مع توزيعه على الفواتير");
        receipts.MapPost("", async (CreateReceiptCommand c, ICommandHandler<CreateReceiptCommand, ReceiptResult> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToCreated(r => $"/api/v1/sales/receipts/{r.Id}"))
            .RequirePermission(Permissions.Sales.CollectionCreate).AddEndpointFilter<IdempotencyFilter>().WithMetadata(DocumentIdentityMetadata.Instance)
            .WithSummary("سند قبض موزع على الفواتير بمطابقة كاملة (BR-08)");

        sales.MapGet("customers/{id:guid}/open-invoices", async (Guid id, IQueryHandler<GetOpenInvoicesQuery, CustomerOpenItems> h, CancellationToken ct) =>
                (await h.Handle(new GetOpenInvoicesQuery(id), ct)).ToOk())
            .RequireAnyPermission(Permissions.Sales.ReceivablesRead, Permissions.Sales.CollectionCreate).WithSummary("فواتير العميل المفتوحة (الأقدم استحقاقاً أولاً)");
        sales.MapGet("customers/{id:guid}/statement", async (Guid id, DateOnly? from, DateOnly? to, IQueryHandler<GetStatementQuery, CustomerStatement> h, CancellationToken ct) =>
                (await h.Handle(new GetStatementQuery(id, from, to), ct)).ToOk())
            .RequirePermission(Permissions.Sales.ReceivablesRead).WithSummary("كشف حساب العميل بالرصيد الجاري وأعمار الديون");
        sales.MapGet("receivables", async (string? search, bool? onlyOverdue, IQueryHandler<GetReceivablesQuery, ReceivablesReport> h, CancellationToken ct) =>
                (await h.Handle(new GetReceivablesQuery(search, onlyOverdue ?? false), ct)).ToOk())
            .RequirePermission(Permissions.Sales.ReceivablesRead).WithSummary("الذمم وأعمار الديون لكل العملاء");

        // ---------- المرتجعات ----------
        var returns = sales.MapGroup("returns");
        returns.MapGet("", async (ReturnStatus? status, Guid? invoiceId, IQueryHandler<GetReturnsQuery, IReadOnlyList<ReturnRow>> h, CancellationToken ct) =>
                (await h.Handle(new GetReturnsQuery(status, invoiceId), ct)).ToOk())
            .RequirePermission(Permissions.Sales.Read).WithSummary("المرتجعات");
        returns.MapPost("", async (CreateReturnCommand c, ICommandHandler<CreateReturnCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToCreated(id => $"/api/v1/sales/returns/{id}"))
            .RequirePermission(Permissions.Sales.ReturnCreate).AddEndpointFilter<IdempotencyFilter>().WithMetadata(DocumentIdentityMetadata.Instance)
            .WithSummary("طلب مرتجع مرتبط بالفاتورة الأصلية (FR-12)");
        returns.MapPost("{id:guid}/approve", async (Guid id, DecisionBody b, ICommandHandler<ApproveReturnCommand, DecisionResult> h, CancellationToken ct) =>
                (await h.Handle(new ApproveReturnCommand(id, b.Note), ct)).ToOk())
            .RequirePermission(Permissions.Governance.ApprovalsDecide).WithSummary("اعتماد المرتجع وترحيله: مخزون، ذمة، إشعار دائن");
        returns.MapPost("{id:guid}/reject", async (Guid id, SalesReasonBody b, ICommandHandler<RejectReturnCommand, DecisionResult> h, CancellationToken ct) =>
                (await h.Handle(new RejectReturnCommand(id, b.Reason), ct)).ToOk())
            .RequirePermission(Permissions.Governance.ApprovalsDecide).WithSummary("رفض المرتجع بسبب");
    }
}
