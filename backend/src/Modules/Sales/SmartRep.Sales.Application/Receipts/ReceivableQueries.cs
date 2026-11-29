using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.Sales.Domain;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Receipts;
using SmartRep.Sales.Domain.Returns;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Receipts;

// ============================================================================
// سندات القبض
// ============================================================================

public sealed record ReceiptRow(
    Guid Id, string Number, DateOnly ReceiptDate, DateTime ReceivedAtUtc, Guid CustomerId, string CustomerCode, string CustomerName, string RepName,
    decimal Amount, PaymentMethod Method, string? Reference, bool IsAutomatic, int Invoices);

public sealed record ReceiptList(IReadOnlyList<ReceiptRow> Items, int Page, int PageSize, int TotalCount, decimal SumAmount, decimal SumCash);

public sealed record GetReceiptsQuery(PageRequest Page, PaymentMethod? Method, Guid? CustomerId, bool IncludeAutomatic, DateOnly? From, DateOnly? To) : IQuery<ReceiptList>;

internal sealed class GetReceiptsHandler(ISalesDbContext db) : IQueryHandler<GetReceiptsQuery, ReceiptList>
{
    public async Task<Result<ReceiptList>> Handle(GetReceiptsQuery query, CancellationToken cancellationToken)
    {
        var receipts = db.Receipts.AsNoTracking();
        if (!query.IncludeAutomatic)
        {
            receipts = receipts.Where(r => !r.IsAutomatic);
        }

        if (query.Method is { } method)
        {
            receipts = receipts.Where(r => r.Method == method);
        }

        if (query.CustomerId is { } customer)
        {
            receipts = receipts.Where(r => r.CustomerId == customer);
        }

        if (query.From is { } from)
        {
            receipts = receipts.Where(r => r.ReceiptDate >= from);
        }

        if (query.To is { } to)
        {
            receipts = receipts.Where(r => r.ReceiptDate <= to);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            receipts = receipts.Where(r => r.Number.Contains(term) || r.CustomerName.Contains(term) || r.CustomerCode.Contains(term) || (r.Reference != null && r.Reference.Contains(term)));
        }

        var sums = await receipts.GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Amount = g.Sum(r => r.Amount), Cash = g.Sum(r => r.Method == PaymentMethod.Cash ? r.Amount : 0) })
            .FirstOrDefaultAsync(cancellationToken);
        var items = await receipts.OrderByDescending(r => r.ReceivedAtUtc).Skip(query.Page.Skip).Take(query.Page.SafePageSize)
            .Select(r => new ReceiptRow(
                r.Id, r.Number, r.ReceiptDate, r.ReceivedAtUtc, r.CustomerId, r.CustomerCode, r.CustomerName, r.RepName, r.Amount, r.Method, r.Reference,
                r.IsAutomatic, r.Allocations.Count))
            .ToListAsync(cancellationToken);
        return new ReceiptList(items, query.Page.SafePage, query.Page.SafePageSize, sums?.Count ?? 0, sums?.Amount ?? 0, sums?.Cash ?? 0);
    }
}

public sealed record ReceiptAllocationView(Guid InvoiceId, string InvoiceNumber, DateOnly InvoiceDate, decimal InvoiceTotal, decimal Amount, decimal BalanceNow);

public sealed record ReceiptDetail(
    Guid Id, string Number, DateOnly ReceiptDate, DateTime ReceivedAtUtc, Guid CustomerId, string CustomerCode, string CustomerName, string? CustomerPhone,
    string RepName, string BranchName, decimal Amount, PaymentMethod Method, string? Reference, bool IsAutomatic, string? Notes, decimal CustomerBalanceNow,
    IReadOnlyList<ReceiptAllocationView> Allocations);

public sealed record GetReceiptQuery(Guid Id) : IQuery<ReceiptDetail>;

internal sealed class GetReceiptHandler(ISalesDbContext db, ICustomerDirectory customers, IOrganizationDirectory organization) : IQueryHandler<GetReceiptQuery, ReceiptDetail>
{
    public async Task<Result<ReceiptDetail>> Handle(GetReceiptQuery query, CancellationToken cancellationToken)
    {
        var receipt = await db.Receipts.AsNoTracking().Include(r => r.Allocations).FirstOrDefaultAsync(r => r.Id == query.Id, cancellationToken);
        if (receipt is null)
        {
            return SalesErrors.ReceiptNotFound;
        }

        var ids = receipt.Allocations.Select(a => a.InvoiceId).ToList();
        var invoices = await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(i => ids.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, i => new { i.InvoiceDate, i.Total, i.Balance }, cancellationToken);
        var profiles = await customers.GetSalesProfilesAsync([receipt.CustomerId], cancellationToken);
        var profile = profiles.Count > 0 ? profiles[0] : null;
        var branch = await organization.GetBranchAsync(receipt.BranchId, cancellationToken);

        return new ReceiptDetail(
            receipt.Id, receipt.Number, receipt.ReceiptDate, receipt.ReceivedAtUtc, receipt.CustomerId, receipt.CustomerCode, receipt.CustomerName,
            profile?.Phone, receipt.RepName, branch?.Name ?? "—", receipt.Amount, receipt.Method, receipt.Reference, receipt.IsAutomatic, receipt.Notes,
            await Receivables.BalanceAsync(db, receipt.CustomerId, cancellationToken),
            receipt.Allocations.Select(a =>
            {
                var inv = invoices.GetValueOrDefault(a.InvoiceId);
                return new ReceiptAllocationView(a.InvoiceId, a.InvoiceNumber, inv?.InvoiceDate ?? default, inv?.Total ?? 0, a.Amount, inv?.Balance ?? 0);
            }).ToList());
    }
}

// ============================================================================
// الفواتير المفتوحة لعميل (لتوزيع سند القبض)
// ============================================================================

public sealed record OpenInvoice(Guid Id, string Number, DateOnly InvoiceDate, DateOnly DueDate, decimal Total, decimal Paid, decimal Balance, int DaysOverdue);

public sealed record CustomerOpenItems(Guid CustomerId, string CustomerName, decimal CreditLimit, decimal Balance, decimal Credits, IReadOnlyList<OpenInvoice> Invoices);

public sealed record GetOpenInvoicesQuery(Guid CustomerId) : IQuery<CustomerOpenItems>;

internal sealed class GetOpenInvoicesHandler(ISalesDbContext db, SalesClock clock, CustomerProfiles customers) : IQueryHandler<GetOpenInvoicesQuery, CustomerOpenItems>
{
    public async Task<Result<CustomerOpenItems>> Handle(GetOpenInvoicesQuery query, CancellationToken cancellationToken)
    {
        var profile = await customers.GetAsync(query.CustomerId, cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var today = clock.Today;
        var invoices = await Receivables.OpenInvoices(db, query.CustomerId).AsNoTracking()
            .OrderBy(i => i.DueDate).ThenBy(i => i.InvoiceDate).ThenBy(i => i.Number)
            .Select(i => new { i.Id, i.Number, i.InvoiceDate, i.DueDate, i.Total, i.PaidAmount, i.Balance })
            .ToListAsync(cancellationToken);
        var credits = await db.CreditNotes.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(c => c.CustomerId == query.CustomerId).SumAsync(c => (decimal?)(c.Amount - c.AppliedToInvoice), cancellationToken) ?? 0;

        return new CustomerOpenItems(
            profile.Value.Id, profile.Value.Name, profile.Value.CreditLimit, invoices.Sum(i => i.Balance) - credits, credits,
            invoices.Select(i => new OpenInvoice(i.Id, i.Number!, i.InvoiceDate, i.DueDate, i.Total, i.PaidAmount, i.Balance,
                Math.Max(0, today.DayNumber - i.DueDate.DayNumber))).ToList());
    }
}

// ============================================================================
// كشف حساب العميل (دفتر الذمم) بالرصيد الجاري وأعمار الديون (FR-11)
// ============================================================================

public sealed record StatementEntry(DateOnly Date, string Kind, Guid DocumentId, string Number, string Description, decimal Debit, decimal Credit, decimal Balance, DateOnly? DueDate);

public sealed record Aging(decimal Current, decimal Days1To30, decimal Days31To60, decimal Days61To90, decimal Over90)
{
    public decimal Total => Current + Days1To30 + Days31To60 + Days61To90 + Over90;

    public decimal Overdue => Days1To30 + Days31To60 + Days61To90 + Over90;

    public static Aging From(IEnumerable<(decimal Balance, DateOnly DueDate)> invoices, DateOnly today)
    {
        decimal c = 0, a = 0, b = 0, d = 0, e = 0;
        foreach (var (balance, due) in invoices)
        {
            var days = today.DayNumber - due.DayNumber;
            switch (days)
            {
                case <= 0: c += balance; break;
                case <= 30: a += balance; break;
                case <= 60: b += balance; break;
                case <= 90: d += balance; break;
                default: e += balance; break;
            }
        }

        return new Aging(c, a, b, d, e);
    }
}

public sealed record CustomerStatement(
    Guid CustomerId, string Code, string Name, string? Phone, string? Address, decimal CreditLimit, int PaymentTermDays, string? RepName,
    DateOnly From, DateOnly To, decimal Opening, decimal TotalDebit, decimal TotalCredit, decimal Closing, Aging Aging, IReadOnlyList<StatementEntry> Entries);

public sealed record GetStatementQuery(Guid CustomerId, DateOnly? From, DateOnly? To) : IQuery<CustomerStatement>;

internal sealed class GetStatementHandler(ISalesDbContext db, SalesClock clock, CustomerProfiles customers) : IQueryHandler<GetStatementQuery, CustomerStatement>
{
    public async Task<Result<CustomerStatement>> Handle(GetStatementQuery query, CancellationToken cancellationToken)
    {
        var profile = await customers.GetAsync(query.CustomerId, cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var id = query.CustomerId;
        var today = clock.Today;
        var to = query.To ?? today;
        var from = query.From ?? to.AddDays(-89);

        // الحركات كلها (بصرف النظر عن المندوب): مدين الفواتير، ودائن السندات والمرتجعات
        var invoices = await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(i => i.CustomerId == id && i.Status == InvoiceStatus.Posted)
            .Select(i => new { i.Id, i.Number, i.InvoiceDate, i.DueDate, i.Total, i.Balance, i.PaymentType, Lines = i.Lines.Count })
            .ToListAsync(cancellationToken);
        var receipts = await db.Receipts.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(r => r.CustomerId == id)
            .Select(r => new { r.Id, r.Number, r.ReceiptDate, r.Amount, r.Method, r.IsAutomatic, r.Reference })
            .ToListAsync(cancellationToken);
        var returns = await db.Returns.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(r => r.CustomerId == id && r.Status == ReturnStatus.Posted)
            .Select(r => new { r.Id, r.Number, r.DecidedAtUtc, r.Total, r.InvoiceNumber })
            .ToListAsync(cancellationToken);

        // الإشعارات الدائنة المستقلة (تصحيح مالي)؛ إشعار المرتجع داخل قيمة المرتجع نفسه فلا يُكرَّر
        var credits = await db.CreditNotes.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(c => c.CustomerId == id && c.SalesReturnId == null)
            .Select(c => new { c.Id, c.Number, c.NoteDate, c.Amount, c.InvoiceNumber, c.Reason })
            .ToListAsync(cancellationToken);

        var all = invoices.Select(i => (Date: i.InvoiceDate, Order: 0, Entry: new StatementEntry(
                    i.InvoiceDate, "Invoice", i.Id, i.Number!, $"فاتورة {(i.PaymentType == PaymentType.Cash ? "نقدية" : "آجلة")} · {i.Lines} صنف",
                    i.Total, 0, 0, i.PaymentType == PaymentType.Credit ? i.DueDate : null)))
            .Concat(receipts.Select(r => (Date: r.ReceiptDate, Order: 1, Entry: new StatementEntry(
                    r.ReceiptDate, "Receipt", r.Id, r.Number,
                    r.IsAutomatic ? "سداد نقدي فوري" : $"سند قبض {MethodName(r.Method)}{(r.Reference is null ? string.Empty : $" ({r.Reference})")}",
                    0, r.Amount, 0, null))))
            .Concat(returns.Select(r =>
            {
                var date = DateOnly.FromDateTime((r.DecidedAtUtc ?? DateTime.UtcNow).AddHours(3));
                return (Date: date, Order: 2, Entry: new StatementEntry(date, "Return", r.Id, r.Number!, $"مرتجع على {r.InvoiceNumber}", 0, r.Total, 0, null));
            }))
            .Concat(credits.Select(c => (Date: c.NoteDate, Order: 3, Entry: new StatementEntry(
                c.NoteDate, "CreditNote", c.Id, c.Number, $"إشعار دائن على {c.InvoiceNumber}: {c.Reason}", 0, c.Amount, 0, null))))
            .OrderBy(x => x.Date).ThenBy(x => x.Order).ThenBy(x => x.Entry.Number, StringComparer.Ordinal)
            .ToList();

        var opening = all.Where(x => x.Date < from).Sum(x => x.Entry.Debit - x.Entry.Credit);
        var running = opening;
        var entries = new List<StatementEntry>();
        foreach (var (date, _, entry) in all.Where(x => x.Date >= from && x.Date <= to))
        {
            running += entry.Debit - entry.Credit;
            entries.Add(entry with { Balance = running });
        }

        var aging = Aging.From(invoices.Where(i => i.Balance > 0).Select(i => (i.Balance, i.DueDate)), today);
        var p = profile.Value;
        return new CustomerStatement(
            p.Id, p.Code, p.Name, p.Phone, p.Address, p.CreditLimit, p.PaymentTermDays, p.CurrentRepName, from, to, opening,
            entries.Sum(e => e.Debit), entries.Sum(e => e.Credit), running, aging, entries);
    }

    private static string MethodName(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "نقداً",
        PaymentMethod.Cheque => "بشيك",
        _ => "بحوالة",
    };
}

// ============================================================================
// تقرير الذمم وأعمار الديون لكل العملاء (ضمن النطاق)
// ============================================================================

public sealed record ReceivableRow(
    Guid CustomerId, string Code, string Name, string RepName, decimal CreditLimit, decimal Balance, decimal Current, decimal Days1To30, decimal Days31To60,
    decimal Days61To90, decimal Over90, int OpenInvoices, int MaxDaysOverdue, DateOnly? LastReceipt, decimal Utilization);

public sealed record ReceivablesReport(Aging Totals, int Customers, int OverdueCustomers, decimal OverLimit, IReadOnlyList<ReceivableRow> Rows);

public sealed record GetReceivablesQuery(string? Search, bool OnlyOverdue) : IQuery<ReceivablesReport>;

internal sealed class GetReceivablesHandler(ISalesDbContext db, SalesClock clock, ICustomerDirectory customers) : IQueryHandler<GetReceivablesQuery, ReceivablesReport>
{
    public async Task<Result<ReceivablesReport>> Handle(GetReceivablesQuery query, CancellationToken cancellationToken)
    {
        var today = clock.Today;
        var open = db.Invoices.AsNoTracking().Where(i => i.Status == InvoiceStatus.Posted && i.Balance > 0);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            open = open.Where(i => i.CustomerName.Contains(term) || i.CustomerCode.Contains(term));
        }

        var invoices = await open.Select(i => new { i.CustomerId, i.CustomerCode, i.CustomerName, i.RepName, i.Balance, i.DueDate, i.InvoiceDate }).ToListAsync(cancellationToken);
        var ids = invoices.Select(i => i.CustomerId).Distinct().ToList();
        var lastReceipts = await db.Receipts.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(r => ids.Contains(r.CustomerId) && !r.IsAutomatic)
            .GroupBy(r => r.CustomerId)
            .Select(g => new { g.Key, Last = g.Max(r => r.ReceiptDate) })
            .ToDictionaryAsync(x => x.Key, x => x.Last, cancellationToken);
        var limits = (await customers.GetSalesProfilesAsync(ids, cancellationToken)).ToDictionary(p => p.Id);

        var rows = invoices.GroupBy(i => i.CustomerId).Select(g =>
        {
            var first = g.OrderByDescending(i => i.InvoiceDate).First();
            var aging = Aging.From(g.Select(i => (i.Balance, i.DueDate)), today);
            var limit = limits.TryGetValue(g.Key, out var p) ? p.CreditLimit : 0;
            return new ReceivableRow(
                g.Key, first.CustomerCode, first.CustomerName, limits.TryGetValue(g.Key, out var pr) && pr.CurrentRepName is { } rep ? rep : first.RepName,
                limit, aging.Total, aging.Current, aging.Days1To30, aging.Days31To60, aging.Days61To90, aging.Over90, g.Count(),
                Math.Max(0, g.Max(i => today.DayNumber - i.DueDate.DayNumber)), lastReceipts.TryGetValue(g.Key, out var last) ? last : null,
                limit <= 0 ? 0 : Math.Round(aging.Total / limit * 100, 1));
        })
        .Where(r => !query.OnlyOverdue || r.MaxDaysOverdue > 0)
        .OrderByDescending(r => r.Over90 + r.Days61To90).ThenByDescending(r => r.Balance)
        .ToList();

        var totals = new Aging(rows.Sum(r => r.Current), rows.Sum(r => r.Days1To30), rows.Sum(r => r.Days31To60), rows.Sum(r => r.Days61To90), rows.Sum(r => r.Over90));
        return new ReceivablesReport(totals, rows.Count, rows.Count(r => r.MaxDaysOverdue > 0), rows.Where(r => r.CreditLimit > 0 && r.Balance > r.CreditLimit).Sum(r => r.Balance - r.CreditLimit), rows);
    }
}
