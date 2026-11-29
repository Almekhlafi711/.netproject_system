using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Sales.Application.Shared;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Receipts;
using SmartRep.Sales.Domain.Returns;
using SmartRep.Sales.Infrastructure.Persistence;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Sales.Infrastructure;

/// <summary>تنفيذ <see cref="ISalesDirectory"/>: يوم المندوب في المبيعات للإغلاق اليومي (UC-19)، وحقائق المستندات للربحية.</summary>
internal sealed class SalesDirectory(SalesDbContext db) : ISalesDirectory
{
    public async Task<IReadOnlyList<ExportDocument>> GetDayDocumentsAsync(Guid companyId, Guid branchId, DateOnly date, CancellationToken cancellationToken)
    {
        // اليوم بتوقيت اليمن (UTC+3) لما يُؤرَّخ بلحظة لا بتاريخ (المرتجعات)
        var start = date.ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var end = start.AddDays(1);
        var invoices = await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(i => i.CompanyId == companyId && i.BranchId == branchId && i.Status == InvoiceStatus.Posted && i.InvoiceDate == date)
            .Select(i => new ExportDocument("Invoice", i.Number!, i.PostedAtUtc ?? i.CreatedAtUtc, i.CustomerCode, i.Total))
            .ToListAsync(cancellationToken);
        var receipts = await db.Receipts.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(r => r.CompanyId == companyId && r.BranchId == branchId && r.ReceiptDate == date)
            .Select(r => new ExportDocument("Receipt", r.Number, r.ReceivedAtUtc, r.CustomerCode, r.Amount))
            .ToListAsync(cancellationToken);
        var returns = await db.Returns.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(r => r.CompanyId == companyId && r.BranchId == branchId && r.Status == ReturnStatus.Posted && r.Number != null
                        && (r.DecidedAtUtc ?? r.RequestedAtUtc) >= start && (r.DecidedAtUtc ?? r.RequestedAtUtc) < end)
            .Select(r => new ExportDocument("Return", r.Number!, r.DecidedAtUtc ?? r.RequestedAtUtc, r.CustomerCode, r.Total))
            .ToListAsync(cancellationToken);
        var credits = await db.CreditNotes.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(c => c.CompanyId == companyId && c.BranchId == branchId && c.SalesReturnId == null && c.NoteDate == date)
            .Select(c => new ExportDocument("CreditNote", c.Number, c.IssuedAtUtc, c.CustomerCode, c.Amount))
            .ToListAsync(cancellationToken);
        return invoices.Concat(receipts).Concat(returns).Concat(credits).OrderBy(d => d.AtUtc).ToList();
    }

    public async Task<IReadOnlyList<RepCategoryActual>> GetRepCategoryActualsAsync(
        IReadOnlyCollection<Guid> repIds, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (repIds.Count == 0)
        {
            return [];
        }

        var sold = await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(i => repIds.Contains(i.RepId) && i.Status == InvoiceStatus.Posted && i.InvoiceDate >= from && i.InvoiceDate <= to)
            .SelectMany(i => i.Lines.Select(l => new { i.RepId, l.Category, l.NetAmount, l.Quantity }))
            .GroupBy(x => new { x.RepId, x.Category })
            .Select(g => new RepCategoryActual(g.Key.RepId, g.Key.Category, g.Sum(x => x.NetAmount), g.Sum(x => x.Quantity)))
            .ToListAsync(cancellationToken);

        // المرتجعات المرحّلة في الفترة تُطرح من مندوب الفاتورة: سطر المرتجع يُقابَل بأول سطر للصنف في فاتورته (كما يُنشأ المرتجع)،
        // وقيمته بصافي سعر البيع بلا ضريبة
        var start = SalesClock.StartUtc(from);
        var end = SalesClock.StartUtc(to.AddDays(1));
        var returned = await (
                from r in db.Returns.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
                where r.Status == ReturnStatus.Posted && r.DecidedAtUtc >= start && r.DecidedAtUtc < end
                join i in db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]) on r.InvoiceId equals i.Id
                where repIds.Contains(i.RepId)
                from l in r.Lines
                select new { i.RepId, r.InvoiceId, l.ProductId, l.Quantity })
            .ToListAsync(cancellationToken);
        if (returned.Count == 0)
        {
            return sold;
        }

        var invoiceIds = returned.Select(r => r.InvoiceId).Distinct().ToList();
        var sources = await db.InvoiceLines.AsNoTracking()
            .Where(l => invoiceIds.Contains(l.InvoiceId))
            .Select(l => new { l.InvoiceId, l.ProductId, l.Category, l.NetAmount, l.Quantity })
            .ToListAsync(cancellationToken);
        var reversals = returned
            .Select(r => (r, line: sources.FirstOrDefault(l => l.InvoiceId == r.InvoiceId && l.ProductId == r.ProductId)))
            .Where(x => x.line is not null && x.line.Quantity > 0)
            .Select(x => new RepCategoryActual(x.r.RepId, x.line!.Category, -(x.r.Quantity * x.line.NetAmount / x.line.Quantity), -x.r.Quantity));

        return sold.Concat(reversals)
            .GroupBy(a => (a.RepId, a.Category))
            .Select(g => new RepCategoryActual(g.Key.RepId, g.Key.Category, g.Sum(a => a.NetSales), g.Sum(a => a.Quantity)))
            .ToList();
    }

    public async Task<IReadOnlyList<OpenCreditDocument>> GetOpenCreditDocumentsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(i => i.CompanyId == companyId && i.Status == InvoiceStatus.Posted && i.Balance > 0)
            .Select(i => new OpenCreditDocument(i.Id, i.InvoiceDate, i.DueDate, i.Balance))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DateOnly>> GetDocumentDaysAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var invoiceDays = await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(i => i.CompanyId == companyId && i.Status == InvoiceStatus.Posted && i.InvoiceDate >= from && i.InvoiceDate <= to)
            .Select(i => i.InvoiceDate).Distinct().ToListAsync(cancellationToken);
        var receiptDays = await db.Receipts.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(r => r.CompanyId == companyId && r.ReceiptDate >= from && r.ReceiptDate <= to)
            .Select(r => r.ReceiptDate).Distinct().ToListAsync(cancellationToken);

        // المرتجعات مؤرخة بلحظة: نحولها ليوم العمل بتوقيت اليمن (UTC+3) كما في التصدير
        var start = from.ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var end = to.ToDateTime(TimeOnly.MinValue).AddDays(1).AddHours(-3);
        var returnTimes = await db.Returns.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(r => r.CompanyId == companyId && r.Status == ReturnStatus.Posted && r.Number != null
                        && (r.DecidedAtUtc ?? r.RequestedAtUtc) >= start && (r.DecidedAtUtc ?? r.RequestedAtUtc) < end)
            .Select(r => r.DecidedAtUtc ?? r.RequestedAtUtc).ToListAsync(cancellationToken);

        return invoiceDays.Concat(receiptDays).Concat(returnTimes.Select(t => DateOnly.FromDateTime(t.AddHours(3))))
            .Distinct().OrderDescending().ToList();
    }

    public async Task<IReadOnlyList<OverdueCustomer>> GetOverdueCustomersAsync(Guid companyId, DateOnly today, CancellationToken cancellationToken)
    {
        var rows = await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(i => i.CompanyId == companyId && i.Status == InvoiceStatus.Posted && i.Balance > 0 && i.DueDate < today)
            .GroupBy(i => new { i.CustomerId, i.CustomerName, i.RepId })
            .Select(g => new { g.Key.CustomerId, g.Key.CustomerName, g.Key.RepId, Overdue = g.Sum(x => x.Balance), Oldest = g.Min(x => x.DueDate) })
            .ToListAsync(cancellationToken);
        return rows.OrderByDescending(r => r.Overdue).Select(r => new OverdueCustomer(r.CustomerId, r.CustomerName, r.RepId, r.Overdue, r.Oldest)).ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, CustomerBalance>> GetBalancesAsync(IReadOnlyCollection<Guid> customerIds, DateOnly today, CancellationToken cancellationToken)
    {
        if (customerIds.Count == 0)
        {
            return new Dictionary<Guid, CustomerBalance>();
        }

        var rows = await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(i => customerIds.Contains(i.CustomerId) && i.Status == InvoiceStatus.Posted)
            .GroupBy(i => i.CustomerId)
            .Select(g => new
            {
                g.Key,
                Balance = g.Sum(x => x.Balance),
                Overdue = g.Sum(x => x.DueDate < today ? x.Balance : 0),
                Last = g.Max(x => x.InvoiceDate),
            })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.Key, r => new CustomerBalance(r.Balance, r.Overdue, r.Last));
    }

    public async Task<IReadOnlyList<InvoicePostedEvent>> GetPostedInvoiceFactsAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var invoices = await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking().Include(i => i.Lines)
            .Where(i => i.CompanyId == companyId && i.Status == InvoiceStatus.Posted)
            .OrderBy(i => i.InvoiceDate).ThenBy(i => i.PostedAtUtc)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        return invoices.Select(i => i.PostedFact()).ToList();
    }

    public async Task<IReadOnlyList<CollectionPostedEvent>> GetCollectionFactsAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var receipts = await db.Receipts.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking().Include(r => r.Allocations)
            .Where(r => r.CompanyId == companyId)
            .OrderBy(r => r.ReceivedAtUtc)
            .ToListAsync(cancellationToken);
        var invoiceIds = receipts.SelectMany(r => r.Allocations.Select(a => a.InvoiceId)).Distinct().ToList();
        var invoices = new Dictionary<Guid, Invoice>();
        foreach (var chunk in invoiceIds.Chunk(1000))
        {
            foreach (var invoice in await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking().Where(i => chunk.Contains(i.Id)).ToListAsync(cancellationToken))
            {
                invoices[invoice.Id] = invoice;
            }
        }

        return receipts
            .Select(r => Receipt.CollectionFact(r, r.Allocations.Where(a => invoices.ContainsKey(a.InvoiceId)).Select(a => (invoices[a.InvoiceId], a.Amount))))
            .Where(f => f.Allocations.Count > 0)
            .ToList();
    }

    public async Task<IReadOnlyList<ReturnPostedEvent>> GetPostedReturnFactsAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var returns = await db.Returns.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking().Include(r => r.Lines)
            .Where(r => r.CompanyId == companyId && r.Status == ReturnStatus.Posted)
            .OrderBy(r => r.DecidedAtUtc)
            .ToListAsync(cancellationToken);
        var invoiceIds = returns.Select(r => r.InvoiceId).Distinct().ToList();
        var invoices = await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking().Include(i => i.Lines)
            .Where(i => invoiceIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, cancellationToken);
        return returns.Where(r => invoices.ContainsKey(r.InvoiceId)).Select(r => r.PostedFact(invoices[r.InvoiceId])).ToList();
    }

    public async Task<RepSalesDay> GetRepDayAsync(Guid repId, DateOnly date, CancellationToken cancellationToken)
    {
        var invoices = db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking().Where(i => i.RepId == repId);
        var posted = await invoices.Where(i => i.Status == InvoiceStatus.Posted && i.InvoiceDate == date)
            .Select(i => new { i.Total, i.PaymentType, Margin = i.NetAmount - i.CostAmount })
            .ToListAsync(cancellationToken);
        var receipts = await db.Receipts.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(r => r.RepId == repId && r.ReceiptDate == date)
            .Select(r => new { r.Amount, r.Method })
            .ToListAsync(cancellationToken);
        var from = SalesClock.StartUtc(date);
        var to = SalesClock.StartUtc(date.AddDays(1));
        var returns = db.Returns.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking().Where(r => r.RepId == repId);
        var returned = await returns.Where(r => r.Status == ReturnStatus.Posted && r.DecidedAtUtc >= from && r.DecidedAtUtc < to)
            .SumAsync(r => (decimal?)r.Total, cancellationToken) ?? 0;
        var pending = await invoices.CountAsync(i => i.Status == InvoiceStatus.PendingApproval, cancellationToken)
                      + await returns.CountAsync(r => r.Status == ReturnStatus.PendingApproval, cancellationToken);

        return new RepSalesDay(
            posted.Count,
            posted.Sum(i => i.Total),
            posted.Where(i => i.PaymentType == PaymentType.Cash).Sum(i => i.Total),
            posted.Where(i => i.PaymentType == PaymentType.Credit).Sum(i => i.Total),
            receipts.Where(r => r.Method == PaymentMethod.Cash).Sum(r => r.Amount),
            receipts.Where(r => r.Method != PaymentMethod.Cash).Sum(r => r.Amount),
            returned,
            posted.Sum(i => i.Margin),
            pending);
    }
}
