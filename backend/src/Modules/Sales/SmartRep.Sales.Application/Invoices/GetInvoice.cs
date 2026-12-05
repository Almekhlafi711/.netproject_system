using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.Sales.Domain;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Receipts;
using SmartRep.Sales.Domain.Returns;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Invoices;

// تفاصيل الفاتورة (مستند للطباعة + سجل التسديد والمرتجعات + الإجراءات المتاحة)

public sealed record InvoiceLineView(
    Guid ProductId, string Code, string Name, string Unit, decimal Quantity, decimal ListPrice, decimal AutoDiscountPercent, string? AutoRuleName,
    decimal ManualDiscountPercent, decimal DiscountPercent, decimal UnitPrice, decimal NetAmount, decimal TaxRate, decimal TaxAmount, decimal LineTotal,
    [property: CostData] decimal UnitCost, [property: CostData] decimal CostAmount, decimal ReturnedQuantity, decimal UnitGross);

public sealed record InvoicePayment(Guid ReceiptId, string Number, DateOnly Date, PaymentMethod Method, decimal Amount, bool IsAutomatic);

public sealed record InvoiceReturnRef(Guid Id, string? Number, ReturnStatus Status, decimal Total, DateTime RequestedAtUtc);

public sealed record InvoiceDetail(
    Guid Id, string? Number, InvoiceStatus Status, PaymentType PaymentType, ApprovalReasons ApprovalReasons, DateOnly InvoiceDate, DateOnly DueDate,
    DateTime? PostedAtUtc, DateTime CreatedAtUtc, Guid CustomerId, string CustomerCode, string CustomerName, string? CustomerPhone, string? CustomerAddress,
    string? CustomerTaxNumber, Guid RepId, string RepName, string BranchName, string? PriceListName, bool LinkedToVisit,
    decimal Gross, decimal Discount, decimal Net, decimal Tax, decimal Total, [property: CostData] decimal Cost, decimal Paid, decimal Returned, decimal Balance, bool Overdue,
    decimal CreditLimitAtSale, decimal OpenBalanceAtSale, decimal RepMaxDiscountAtSale, string? DecidedByName, DateTime? DecidedAtUtc, string? DecisionNote,
    string? Notes, bool IsMigrated, IReadOnlyList<InvoiceLineView> Lines, IReadOnlyList<InvoicePayment> Payments, IReadOnlyList<InvoiceReturnRef> Returns,
    bool CanApprove, bool CanCancel, bool CanReturn, bool CanCollect,
    decimal Credited = 0, IReadOnlyList<InvoiceCreditNoteRef>? CreditNotes = null, bool CanCreditNote = false, decimal Creditable = 0);

/// <summary>إشعار دائن على الفاتورة: مستقل (تصحيح مالي) أو ناتج مرتجع زاد عن رصيدها.</summary>
public sealed record InvoiceCreditNoteRef(Guid Id, string Number, DateOnly Date, decimal Amount, decimal AppliedToInvoice, string Reason, bool FromReturn, string? IssuedByName);

public sealed record GetInvoiceQuery(Guid Id) : IQuery<InvoiceDetail>;

internal sealed class GetInvoiceHandler(
    ISalesDbContext db, SalesAccess access, SalesClock clock, CustomerProfiles customers, ICustomerDirectory directory, IOrganizationDirectory organization,
    ICurrentUser user, IPolicyProvider policies) : IQueryHandler<GetInvoiceQuery, InvoiceDetail>
{
    public async Task<Result<InvoiceDetail>> Handle(GetInvoiceQuery query, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices.AsNoTracking().Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == query.Id, cancellationToken);
        if (invoice is null)
        {
            // فاتورة لعميل أصل إليه باعها مندوب آخر (عميل منقول)
            invoice = await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking().Include(i => i.Lines)
                .FirstOrDefaultAsync(i => i.Id == query.Id, cancellationToken);
            if (invoice is null || (await customers.GetAsync(invoice.CustomerId, cancellationToken)).IsFailure)
            {
                return SalesErrors.InvoiceNotFound;
            }
        }

        var payments = await db.ReceiptAllocations.AsNoTracking()
            .Where(a => a.InvoiceId == invoice.Id)
            .Join(db.Receipts.IgnoreQueryFilters([QueryFilters.DataScope]), a => a.ReceiptId, r => r.Id, (a, r) => new { a, r })
            .OrderBy(x => x.r.ReceivedAtUtc)
            .Select(x => new InvoicePayment(x.r.Id, x.r.Number, x.r.ReceiptDate, x.r.Method, x.a.Amount, x.r.IsAutomatic))
            .ToListAsync(cancellationToken);

        var returns = await db.Returns.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(r => r.InvoiceId == invoice.Id)
            .OrderBy(r => r.RequestedAtUtc)
            .Select(r => new InvoiceReturnRef(r.Id, r.Number, r.Status, r.Total, r.RequestedAtUtc))
            .ToListAsync(cancellationToken);

        var credits = await db.CreditNotes.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(c => c.InvoiceId == invoice.Id)
            .OrderBy(c => c.IssuedAtUtc)
            .Select(c => new InvoiceCreditNoteRef(c.Id, c.Number, c.NoteDate, c.Amount, c.AppliedToInvoice, c.Reason, c.SalesReturnId != null, c.IssuedByName))
            .ToListAsync(cancellationToken);
        var creditable = invoice.Status == InvoiceStatus.Posted
            ? Math.Max(0, invoice.Total - invoice.ReturnedAmount - credits.Where(c => !c.FromReturn).Sum(c => c.Amount))
            : 0;

        var profiles = await directory.GetSalesProfilesAsync([invoice.CustomerId], cancellationToken);
        var profile = profiles.Count > 0 ? profiles[0] : null;
        var branch = await organization.GetBranchAsync(invoice.BranchId, cancellationToken);
        var window = await policies.GetIntAsync(PolicyKeys.ReturnWindowDays, 30, cancellationToken);
        var today = clock.Today;
        var pending = invoice.Status == InvoiceStatus.PendingApproval;

        return new InvoiceDetail(
            invoice.Id, invoice.Number, invoice.Status, invoice.PaymentType, invoice.ApprovalReasons, invoice.InvoiceDate, invoice.DueDate, invoice.PostedAtUtc,
            invoice.CreatedAtUtc, invoice.CustomerId, invoice.CustomerCode, invoice.CustomerName, profile?.Phone, profile?.Address, profile?.TaxNumber,
            invoice.RepId, invoice.RepName, branch?.Name ?? "—", invoice.PriceListName, invoice.VisitId is not null,
            invoice.GrossAmount, invoice.DiscountAmount, invoice.NetAmount, invoice.TaxAmount, invoice.Total, invoice.CostAmount, invoice.PaidAmount,
            invoice.ReturnedAmount, invoice.Balance, invoice.IsOverdue(today), invoice.CreditLimitAtSale, invoice.OpenBalanceAtSale,
            invoice.RepMaxDiscountAtSale, invoice.DecidedByName, invoice.DecidedAtUtc, invoice.DecisionNote, invoice.Notes, invoice.IsMigrated,
            invoice.Lines.OrderBy(l => l.ProductCode, StringComparer.Ordinal).Select(l => new InvoiceLineView(
                l.ProductId, l.ProductCode, l.ProductName, l.Unit, l.Quantity, l.ListPrice, l.AutoDiscountPercent, l.AutoRuleName, l.ManualDiscountPercent,
                l.DiscountPercent, l.UnitPrice, l.NetAmount, l.TaxRate, l.TaxAmount, l.LineTotal, l.UnitCost, l.CostAmount, l.ReturnedQuantity,
                Math.Round(l.UnitGross, 2))).ToList(),
            payments,
            returns,
            CanApprove: pending && access.CanDecide && invoice.RepId != access.UserId,
            CanCancel: pending && invoice.RepId == access.UserId,
            CanReturn: invoice.Status == InvoiceStatus.Posted && user.HasPermission(Permissions.Sales.ReturnCreate)
                       && today.DayNumber - invoice.InvoiceDate.DayNumber <= window && invoice.Lines.Any(l => l.Quantity > l.ReturnedQuantity),
            CanCollect: invoice.Status == InvoiceStatus.Posted && invoice.Balance > 0 && user.HasPermission(Permissions.Sales.CollectionCreate),
            Credited: invoice.CreditedAmount,
            CreditNotes: credits,
            CanCreditNote: creditable > 0 && user.HasPermission(Permissions.Sales.CreditNoteIssue),
            Creditable: creditable);
    }
}
