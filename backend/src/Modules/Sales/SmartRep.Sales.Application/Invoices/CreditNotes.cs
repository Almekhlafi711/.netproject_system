using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.Sales.Domain;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Returns;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Invoices;

// ============================================================================
// الإشعار الدائن على فاتورة مرحّلة (UC-13، FR-12، BR-07): الفاتورة المرحّلة لا تُعدَّل، وأي تصحيح مالي (خطأ سعر، خصم متفق
// عليه لم يُطبَّق، تسوية تجارية) يصدر به مدير المبيعات مستنداً رسمياً مرقّماً بسببه. يُخصم من رصيد الفاتورة أولاً، والزائد
// (فاتورة مسددة) رصيد دائن للعميل؛ ويُخفَّض به صافي مبيعات الفاتورة في الربحية، ويُصدَّر إلى ERP ضمن دفعة يومه.
// البضاعة لا تعود بإشعار دائن: إعادتها مرتجع (UC-12).
// ============================================================================

public sealed record IssueCreditNoteCommand(Guid InvoiceId, decimal Amount, string Reason) : ICommand<CreditNoteResult>;

public sealed record CreditNoteResult(Guid Id, string Number, decimal Amount, decimal AppliedToInvoice, decimal CustomerCredit, decimal InvoiceBalance);

internal sealed class IssueCreditNoteValidator : AbstractValidator<IssueCreditNoteCommand>
{
    public IssueCreditNoteValidator()
    {
        RuleFor(c => c.InvoiceId).NotEmpty();
        RuleFor(c => c.Amount).GreaterThan(0).WithMessage("المبلغ يجب أن يكون موجباً.");
        RuleFor(c => c.Reason).NotEmpty().WithMessage("سبب الإشعار الدائن مطلوب (يُحفظ في المستند وسجل التدقيق).")
            .MinimumLength(5).WithMessage("اكتب سبباً واضحاً (5 أحرف على الأقل).").MaximumLength(300);
    }
}

internal sealed class IssueCreditNoteHandler(ISalesDbContext db, ISalesUnitOfWork uow, SalesClock clock, ICurrentUser user)
    : ICommandHandler<IssueCreditNoteCommand, CreditNoteResult>
{
    public async Task<Result<CreditNoteResult>> Handle(IssueCreditNoteCommand command, CancellationToken cancellationToken)
    {
        var result = await uow.InTransactionAsync<CreditNoteResult>(async _ =>
        {
            // النطاق: مدير المبيعات يرى فواتير فرعه (المرشح العام)، فالفاتورة خارج نطاقه «غير موجودة»
            var invoice = await db.Invoices.Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == command.InvoiceId, cancellationToken);
            if (invoice is null)
            {
                return Result.Failure<CreditNoteResult>(SalesErrors.InvoiceNotFound);
            }

            if (invoice.Status != InvoiceStatus.Posted)
            {
                return Result.Failure<CreditNoteResult>(SalesErrors.CreditNoteNotPosted);
            }

            // الحد: إجمالي الفاتورة ناقص ما رُدّ بالمرتجعات وما صدر عليها من إشعارات تصحيح سابقة
            var previous = await db.CreditNotes.IgnoreQueryFilters([QueryFilters.DataScope])
                .Where(c => c.InvoiceId == invoice.Id && c.SalesReturnId == null).SumAsync(c => (decimal?)c.Amount, cancellationToken) ?? 0;
            var max = invoice.Total - invoice.ReturnedAmount - previous;
            if (command.Amount > max)
            {
                return Result.Failure<CreditNoteResult>(SalesErrors.CreditNoteExceeds(max));
            }

            var number = await uow.NextNumberAsync("CRN", invoice.BranchId, cancellationToken);
            var note = CreditNote.ForInvoice(number, invoice, command.Amount, command.Reason,
                new Actor(user.UserId, user.FullName ?? user.UserName ?? "مدير المبيعات"), clock.Today, clock.UtcNow);
            db.CreditNotes.Add(note);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(new CreditNoteResult(note.Id, note.Number, note.Amount, note.AppliedToInvoice, note.Amount - note.AppliedToInvoice, invoice.Balance));
        }, cancellationToken);
        return result;
    }
}

// ---------- القائمة ----------

public sealed record CreditNoteRow(
    Guid Id, string Number, DateOnly Date, Guid InvoiceId, string InvoiceNumber, Guid CustomerId, string CustomerCode, string CustomerName,
    decimal Amount, decimal AppliedToInvoice, decimal CustomerCredit, string Reason, string Source, string? IssuedByName);

/// <summary>TotalCount بعد مرشح النوع (للترقيم)؛ PeriodCount والمبالغ لكل إشعارات الفترة.</summary>
public sealed record CreditNoteList(IReadOnlyList<CreditNoteRow> Items, int TotalCount, int PeriodCount, decimal Total, decimal Adjustments, decimal FromReturns);

/// <summary>Source: Adjustment (تصحيح مالي مستقل) أو Return (من مرتجع)، وفارغ للكل.</summary>
public sealed record GetCreditNotesQuery(string? Search, DateOnly? From, DateOnly? To, int Page = 1, int PageSize = 25, string? Source = null) : IQuery<CreditNoteList>;

internal sealed class GetCreditNotesHandler(ISalesDbContext db) : IQueryHandler<GetCreditNotesQuery, CreditNoteList>
{
    public async Task<Result<CreditNoteList>> Handle(GetCreditNotesQuery query, CancellationToken cancellationToken)
    {
        var q = db.CreditNotes.AsNoTracking();
        if (query.From is { } from)
        {
            q = q.Where(c => c.NoteDate >= from);
        }

        if (query.To is { } to)
        {
            q = q.Where(c => c.NoteDate <= to);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim();
            q = q.Where(c => c.Number.Contains(s) || c.InvoiceNumber.Contains(s) || c.CustomerName.Contains(s) || c.CustomerCode.Contains(s));
        }

        var totals = await q.GroupBy(_ => 1).Select(g => new
        {
            Count = g.Count(),
            Total = g.Sum(c => c.Amount),
            Adjustments = g.Where(c => c.SalesReturnId == null).Sum(c => c.Amount),
        }).FirstOrDefaultAsync(cancellationToken);

        var count = totals?.Count ?? 0;
        if (query.Source is "Adjustment" or "Return")
        {
            q = query.Source == "Adjustment" ? q.Where(c => c.SalesReturnId == null) : q.Where(c => c.SalesReturnId != null);
            count = await q.CountAsync(cancellationToken);
        }

        var size = Math.Clamp(query.PageSize, 1, 200);
        var items = await q.OrderByDescending(c => c.IssuedAtUtc).Skip((Math.Max(1, query.Page) - 1) * size).Take(size)
            .Select(c => new CreditNoteRow(
                c.Id, c.Number, c.NoteDate, c.InvoiceId, c.InvoiceNumber, c.CustomerId, c.CustomerCode, c.CustomerName, c.Amount, c.AppliedToInvoice,
                c.Amount - c.AppliedToInvoice, c.Reason, c.SalesReturnId == null ? "Adjustment" : "Return", c.IssuedByName))
            .ToListAsync(cancellationToken);

        return new CreditNoteList(items, count, totals?.Count ?? 0, totals?.Total ?? 0, totals?.Adjustments ?? 0, (totals?.Total ?? 0) - (totals?.Adjustments ?? 0));
    }
}
