using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.Sales.Domain;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Invoices;

// قائمة الفواتير

public sealed record InvoiceRow(
    Guid Id, string? Number, InvoiceStatus Status, PaymentType PaymentType, DateOnly InvoiceDate, DateOnly DueDate, Guid CustomerId, string CustomerCode,
    string CustomerName, Guid RepId, string RepName, int LinesCount, decimal Total, decimal Paid, decimal Returned, decimal Balance, bool Overdue,
    ApprovalReasons ApprovalReasons, [property: CostData] decimal Margin, DateTime CreatedAtUtc);

public sealed record InvoiceList(IReadOnlyList<InvoiceRow> Items, int Page, int PageSize, int TotalCount, decimal SumTotal, decimal SumBalance, decimal SumOverdue);

public enum Settlement
{
    Open = 0,
    Overdue = 1,
    Paid = 2,
}

public sealed record GetInvoicesQuery(
    PageRequest Page, InvoiceStatus? Status, PaymentType? Payment, Settlement? Settlement, Guid? CustomerId, Guid? RepId, DateOnly? From, DateOnly? To)
    : IQuery<InvoiceList>;

internal sealed class GetInvoicesHandler(ISalesDbContext db, SalesClock clock, CustomerProfiles customers) : IQueryHandler<GetInvoicesQuery, InvoiceList>
{
    public async Task<Result<InvoiceList>> Handle(GetInvoicesQuery query, CancellationToken cancellationToken)
    {
        IQueryable<Invoice> invoices = db.Invoices.AsNoTracking();
        if (query.CustomerId is { } customerId)
        {
            // سجل العميل كاملاً (ولو باعه مندوب سابق) لمن يصل للعميل نفسه
            if ((await customers.GetAsync(customerId, cancellationToken)).IsFailure)
            {
                return SalesErrors.CustomerNotFound;
            }

            invoices = db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking().Where(i => i.CustomerId == customerId);
        }

        var today = clock.Today;
        invoices = query.Status is { } status ? invoices.Where(i => i.Status == status) : invoices.Where(i => i.Status != InvoiceStatus.Cancelled);
        if (query.Payment is { } payment)
        {
            invoices = invoices.Where(i => i.PaymentType == payment);
        }

        invoices = query.Settlement switch
        {
            Settlement.Open => invoices.Where(i => i.Status == InvoiceStatus.Posted && i.Balance > 0),
            Settlement.Overdue => invoices.Where(i => i.Status == InvoiceStatus.Posted && i.Balance > 0 && i.DueDate < today),
            Settlement.Paid => invoices.Where(i => i.Status == InvoiceStatus.Posted && i.Balance <= 0),
            _ => invoices,
        };

        if (query.RepId is { } rep)
        {
            invoices = invoices.Where(i => i.RepId == rep);
        }

        if (query.From is { } from)
        {
            invoices = invoices.Where(i => i.InvoiceDate >= from);
        }

        if (query.To is { } to)
        {
            invoices = invoices.Where(i => i.InvoiceDate <= to);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            invoices = invoices.Where(i => (i.Number != null && i.Number.Contains(term)) || i.CustomerName.Contains(term) || i.CustomerCode.Contains(term));
        }

        var sums = await invoices.GroupBy(_ => 1).Select(g => new
        {
            Count = g.Count(),
            Total = g.Sum(i => i.Total),
            Balance = g.Sum(i => i.Status == InvoiceStatus.Posted ? i.Balance : 0),
            Overdue = g.Sum(i => i.Status == InvoiceStatus.Posted && i.DueDate < today ? i.Balance : 0),
        }).FirstOrDefaultAsync(cancellationToken);

        var items = await invoices
            .OrderByDescending(i => i.Status == InvoiceStatus.PendingApproval)
            .ThenByDescending(i => i.InvoiceDate)
            .ThenByDescending(i => i.Number)
            .Skip(query.Page.Skip).Take(query.Page.SafePageSize)
            .Select(i => new InvoiceRow(
                i.Id, i.Number, i.Status, i.PaymentType, i.InvoiceDate, i.DueDate, i.CustomerId, i.CustomerCode, i.CustomerName, i.RepId, i.RepName,
                i.Lines.Count, i.Total, i.PaidAmount, i.ReturnedAmount, i.Balance, i.Status == InvoiceStatus.Posted && i.Balance > 0 && i.DueDate < today,
                i.ApprovalReasons, i.NetAmount - i.CostAmount, i.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return new InvoiceList(items, query.Page.SafePage, query.Page.SafePageSize, sums?.Count ?? 0, sums?.Total ?? 0, sums?.Balance ?? 0, sums?.Overdue ?? 0);
    }
}
