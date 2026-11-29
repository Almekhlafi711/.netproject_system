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
using SmartRep.Sales.Domain.Pricing;
using SmartRep.Sales.Domain.Receipts;
using SmartRep.Sales.Domain.Returns;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Invoices;

// ============================================================================
// كتالوج البيع (نقطة البيع الميدانية)
// ============================================================================

public sealed record SellRule(string Name, decimal MinQuantity, decimal Percent);

public sealed record SellItem(
    Guid ProductId, string Code, string Name, string Category, string Unit, int PackSize, decimal Price, decimal MinPrice, decimal TaxRate,
    decimal VanQuantity, decimal MaxDiscountPercent, IReadOnlyList<SellRule> Rules);

public sealed record SellCustomer(
    Guid Id, string Code, string Name, string Segment, string? Phone, string? Address, decimal CreditLimit, int PaymentTermDays,
    decimal Balance, decimal Available, decimal Overdue, int OpenInvoices, string? PriceListName, bool CreditHold = false, string? CreditHoldReason = null);

public sealed record SellCatalog(SellCustomer Customer, decimal RepMaxDiscount, bool HasOpenTrip, bool VisitMatches, DateTime? VisitStartedAtUtc, IReadOnlyList<SellItem> Items);

public sealed record GetSellCatalogQuery(Guid CustomerId) : IQuery<SellCatalog>;

internal sealed class GetSellCatalogHandler(
    ISalesDbContext db, SalesAccess access, SalesClock clock, CustomerProfiles customers, ICatalogDirectory catalog, IVanStock van, IFieldDirectory field,
    IPolicyProvider policies) : IQueryHandler<GetSellCatalogQuery, SellCatalog>
{
    public async Task<Result<SellCatalog>> Handle(GetSellCatalogQuery query, CancellationToken cancellationToken)
    {
        var profile = await customers.GetAsync(query.CustomerId, cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var p = profile.Value;
        var (list, prices) = await catalog.GetPricesAsync(p.PriceListId, null, clock.Today, cancellationToken);
        var rules = await catalog.GetDiscountRulesAsync(clock.Today, cancellationToken);
        var stock = await van.GetBalancesAsync(access.UserId, cancellationToken);

        var open = await Receivables.OpenInvoices(db, p.Id).Select(i => new { i.Balance, i.DueDate }).ToListAsync(cancellationToken);
        var balance = await Receivables.BalanceAsync(db, p.Id, cancellationToken);
        var overdue = open.Where(i => i.DueDate < clock.Today).Sum(i => i.Balance);

        var items = prices
            .Select(x =>
            {
                var info = InvoicePricer.ToInfo(x);
                var applicable = rules.Select(InvoicePricer.ToRule)
                    .Where(r => r.Target switch { "Product" => r.ProductId == x.ProductId, "Category" => r.Category == x.Category, _ => true })
                    .OrderBy(r => r.MinQuantity)
                    .Select(r => new SellRule(r.Name, r.MinQuantity, r.Percent))
                    .ToList();
                var maxDiscount = info.ListPrice <= 0 ? 0 : Math.Round((1 - (info.MinPrice / info.ListPrice)) * 100, 2);
                return new SellItem(x.ProductId, x.Code, x.Name, x.Category, x.Unit, x.PackSize, x.Price, x.MinPrice, x.TaxRate,
                    stock.GetValueOrDefault(x.ProductId), maxDiscount, applicable);
            })
            .OrderByDescending(i => i.VanQuantity > 0)
            .ThenBy(i => i.Category, StringComparer.Ordinal)
            .ThenBy(i => i.Name, StringComparer.Ordinal)
            .ToList();

        var visit = await field.GetOpenVisitAsync(access.UserId, cancellationToken);
        var customer = new SellCustomer(
            p.Id, p.Code, p.Name, p.Segment, p.Phone, p.Address, p.CreditLimit, p.PaymentTermDays, balance, Math.Max(0, p.CreditLimit - balance), overdue,
            open.Count, list?.Name, p.CreditHold, p.CreditHoldReason);

        return new SellCatalog(
            customer,
            await policies.GetDecimalAsync(PolicyKeys.RepMaxDiscountPercent, 5, cancellationToken),
            await field.HasOpenTripAsync(access.UserId, cancellationToken),
            visit?.CustomerId == p.Id,
            visit?.CustomerId == p.Id ? visit.CheckInAtUtc : null,
            items);
    }
}

// ============================================================================
// عرض السعر اللحظي: نفس محرك الترحيل بلا حفظ، فيرى المندوب الأثر قبل الضغط على «ترحيل»
// ============================================================================

public sealed record QuoteLine(
    Guid ProductId, string Code, string Name, string Unit, decimal Quantity, decimal ListPrice, decimal MinPrice, decimal AutoDiscountPercent,
    string? AutoRuleName, decimal ManualDiscountPercent, decimal DiscountPercent, decimal UnitPrice, decimal NetAmount, decimal TaxAmount,
    decimal LineTotal, decimal Available, bool Shortage, bool BelowMinPrice, bool ExceedsDiscount, decimal Margin);

public sealed record InvoiceQuote(
    IReadOnlyList<QuoteLine> Lines, decimal Gross, decimal Discount, decimal Net, decimal Tax, decimal Total, decimal Cost, decimal Margin,
    decimal CreditLimit, decimal OpenBalance, decimal BalanceAfter, bool ExceedsCredit, bool ExceedsDiscount, bool RequiresApproval,
    IReadOnlyList<string> Blocking);

public sealed record QuoteInvoiceQuery(Guid CustomerId, PaymentType PaymentType, IReadOnlyList<SaleLineInput> Lines) : IQuery<InvoiceQuote>;

internal sealed class QuoteInvoiceHandler(
    ISalesDbContext db, SalesAccess access, SalesClock clock, CustomerProfiles customers, InvoicePricer pricer, IVanStock van, IPolicyProvider policies)
    : IQueryHandler<QuoteInvoiceQuery, InvoiceQuote>
{
    public async Task<Result<InvoiceQuote>> Handle(QuoteInvoiceQuery query, CancellationToken cancellationToken)
    {
        var profile = await customers.GetAsync(query.CustomerId, cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var lines = query.Lines.Where(l => l.Quantity > 0).GroupBy(l => l.ProductId).Select(g => g.Last()).ToList();
        var balance = await Receivables.BalanceAsync(db, profile.Value.Id, cancellationToken);
        if (lines.Count == 0)
        {
            return new InvoiceQuote([], 0, 0, 0, 0, 0, 0, 0, profile.Value.CreditLimit, balance, balance, false, false, false, []);
        }

        var priced = await pricer.PriceAsync(profile.Value.PriceListId, lines, clock.Today, cancellationToken);
        if (priced.IsFailure)
        {
            return priced.Error;
        }

        var stock = await van.GetBalancesAsync(access.UserId, cancellationToken);
        var maxDiscount = await policies.GetDecimalAsync(PolicyKeys.RepMaxDiscountPercent, 5, cancellationToken);
        var blocking = new List<string>();
        var rows = priced.Value.Lines.Select(l =>
        {
            var available = stock.GetValueOrDefault(l.Product.ProductId);
            var shortage = l.Quantity > available;
            if (shortage)
            {
                blocking.Add(SalesErrors.InsufficientVanStock(l.Product.Name, available, l.Quantity).Message);
            }

            if (l.BelowMinPrice)
            {
                blocking.Add(SalesErrors.BelowMinPrice(l.Product.Name, l.Product.MinPrice).Message);
            }

            return new QuoteLine(
                l.Product.ProductId, l.Product.Code, l.Product.Name, l.Product.Unit, l.Quantity, l.Product.ListPrice, l.Product.MinPrice,
                l.AutoDiscountPercent, l.AutoRuleName, l.ManualDiscountPercent, l.DiscountPercent, l.UnitPrice, l.NetAmount, l.TaxAmount, l.LineTotal,
                available, shortage, l.BelowMinPrice, l.ManualDiscountPercent > maxDiscount, l.Margin);
        }).ToList();

        var total = rows.Sum(r => r.LineTotal);
        var exceedsCredit = query.PaymentType == PaymentType.Credit && balance + total > profile.Value.CreditLimit;
        var exceedsDiscount = rows.Any(r => r.ExceedsDiscount);
        var cost = priced.Value.Lines.Sum(l => l.CostAmount);
        var net = rows.Sum(r => r.NetAmount);

        return new InvoiceQuote(
            rows, priced.Value.Lines.Sum(l => l.GrossAmount), priced.Value.Lines.Sum(l => l.DiscountAmount), net, rows.Sum(r => r.TaxAmount), total,
            cost, net - cost, profile.Value.CreditLimit, balance, query.PaymentType == PaymentType.Credit ? balance + total : balance,
            exceedsCredit, exceedsDiscount, exceedsCredit || exceedsDiscount, blocking);
    }
}

// ============================================================================
// قائمة الفواتير
// ============================================================================

public sealed record InvoiceRow(
    Guid Id, string? Number, InvoiceStatus Status, PaymentType PaymentType, DateOnly InvoiceDate, DateOnly DueDate, Guid CustomerId, string CustomerCode,
    string CustomerName, Guid RepId, string RepName, int LinesCount, decimal Total, decimal Paid, decimal Returned, decimal Balance, bool Overdue,
    ApprovalReasons ApprovalReasons, decimal Margin, DateTime CreatedAtUtc);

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

// ============================================================================
// تفاصيل الفاتورة (مستند للطباعة + سجل التسديد والمرتجعات + الإجراءات المتاحة)
// ============================================================================

public sealed record InvoiceLineView(
    Guid ProductId, string Code, string Name, string Unit, decimal Quantity, decimal ListPrice, decimal AutoDiscountPercent, string? AutoRuleName,
    decimal ManualDiscountPercent, decimal DiscountPercent, decimal UnitPrice, decimal NetAmount, decimal TaxRate, decimal TaxAmount, decimal LineTotal,
    decimal UnitCost, decimal CostAmount, decimal ReturnedQuantity, decimal UnitGross);

public sealed record InvoicePayment(Guid ReceiptId, string Number, DateOnly Date, PaymentMethod Method, decimal Amount, bool IsAutomatic);

public sealed record InvoiceReturnRef(Guid Id, string? Number, ReturnStatus Status, decimal Total, DateTime RequestedAtUtc);

public sealed record InvoiceDetail(
    Guid Id, string? Number, InvoiceStatus Status, PaymentType PaymentType, ApprovalReasons ApprovalReasons, DateOnly InvoiceDate, DateOnly DueDate,
    DateTime? PostedAtUtc, DateTime CreatedAtUtc, Guid CustomerId, string CustomerCode, string CustomerName, string? CustomerPhone, string? CustomerAddress,
    string? CustomerTaxNumber, Guid RepId, string RepName, string BranchName, string? PriceListName, bool LinkedToVisit,
    decimal Gross, decimal Discount, decimal Net, decimal Tax, decimal Total, decimal Cost, decimal Paid, decimal Returned, decimal Balance, bool Overdue,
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

// ============================================================================
// يوم المندوب في المبيعات + طابور الاعتمادات
// ============================================================================

/// <summary>مستند حديث في يوم المندوب؛ للفاتورة رصيدها المتبقي (مسددة أو جزئياً أو غير مسددة).</summary>
public sealed record DocRef(string Kind, Guid Id, string? Number, string CustomerName, decimal Amount, string Status, DateTime AtUtc, decimal Balance = 0, string? PaymentType = null);

/// <summary>
/// يوم المندوب: مبيعاته وتحصيله ونقده اليوم، ووتيرته نحو هدف الشهر. الهدف اليومي العادل = ما تبقى من هدف الشهر
/// (بالصافي قبل الضريبة) ÷ أيام العمل المتبقية شاملة اليوم (الجمعة عطلة)، فيرتفع لمن تأخر وينخفض لمن سبق.
/// هدف التحصيل اليوم = ما استحق على عملائه حتى اليوم ولم يُسدَّد (المتأخر + المستحق اليوم).
/// </summary>
public sealed record MySalesDay(
    bool HasOpenTrip, Guid? VisitCustomerId, string? VisitCustomerName, DateTime? VisitStartedAtUtc, int Invoices, decimal Sales, decimal CashSales,
    decimal CreditSales, decimal Collected, decimal CashInHand, int Pending, decimal Margin, IReadOnlyList<DocRef> Recent,
    decimal NetSales = 0, decimal DailyTarget = 0, decimal MonthSales = 0, decimal MonthTarget = 0, int WorkDaysLeft = 0,
    decimal DueToCollect = 0, int OverdueCustomers = 0, int Customers = 0);

public sealed record GetMySalesDayQuery : IQuery<MySalesDay>;

internal sealed class GetMySalesDayHandler(ISalesDbContext db, SalesAccess access, SalesClock clock, IFieldDirectory field, IPlanDirectory plans)
    : IQueryHandler<GetMySalesDayQuery, MySalesDay>
{
    public async Task<Result<MySalesDay>> Handle(GetMySalesDayQuery query, CancellationToken cancellationToken)
    {
        var me = access.UserId;
        var today = clock.Today;
        var invoices = await db.Invoices.AsNoTracking()
            .Where(i => i.RepId == me && (i.InvoiceDate == today || i.Status == InvoiceStatus.PendingApproval) && i.Status != InvoiceStatus.Cancelled)
            .Select(i => new { i.Id, i.Number, i.CustomerName, i.Total, i.NetAmount, i.Balance, i.Status, i.PaymentType, i.InvoiceDate, i.CreatedAtUtc, i.PostedAtUtc, Margin = i.NetAmount - i.CostAmount })
            .ToListAsync(cancellationToken);
        var receipts = await db.Receipts.AsNoTracking()
            .Where(r => r.RepId == me && r.ReceiptDate == today)
            .Select(r => new { r.Id, r.Number, r.CustomerName, r.Amount, r.Method, r.IsAutomatic, r.ReceivedAtUtc })
            .ToListAsync(cancellationToken);

        var posted = invoices.Where(i => i.Status == InvoiceStatus.Posted && i.InvoiceDate == today).ToList();
        var visit = await field.GetOpenVisitAsync(me, cancellationToken);
        var recent = invoices.Select(i => new DocRef("Invoice", i.Id, i.Number, i.CustomerName, i.Total, i.Status.ToString(), i.PostedAtUtc ?? i.CreatedAtUtc, i.Balance, i.PaymentType.ToString()))
            .Concat(receipts.Where(r => !r.IsAutomatic).Select(r => new DocRef("Receipt", r.Id, r.Number, r.CustomerName, r.Amount, "Posted", r.ReceivedAtUtc)))
            .OrderByDescending(d => d.AtUtc)
            .Take(12)
            .ToList();

        // وتيرة الشهر: صافي ما رُحّل قبل اليوم (بلا ضريبة، كأساس الهدف) وما تبقى من أيام العمل
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var monthBefore = await db.Invoices.AsNoTracking()
            .Where(i => i.RepId == me && i.Status == InvoiceStatus.Posted && i.InvoiceDate >= monthStart && i.InvoiceDate < today)
            .SumAsync(i => (decimal?)i.NetAmount, cancellationToken) ?? 0;
        var target = (await plans.GetTargetsAsync(monthStart, cancellationToken)).FirstOrDefault(t => t.RepId == me);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var workDaysLeft = Enumerable.Range(0, monthEnd.DayNumber - today.DayNumber + 1).Count(d => today.AddDays(d).DayOfWeek != DayOfWeek.Friday);
        var todayNet = posted.Sum(i => i.NetAmount);
        var dailyTarget = target is null ? 0 : Math.Round(Math.Max(0, target.AmountTarget - monthBefore) / Math.Max(1, workDaysLeft), 0);

        // المستحق للتحصيل حتى اليوم على عملائه، وعدد من تأخر منهم
        var due = await db.Invoices.AsNoTracking()
            .Where(i => i.RepId == me && i.Status == InvoiceStatus.Posted && i.Balance > 0 && i.DueDate <= today)
            .GroupBy(i => i.CustomerId)
            .Select(g => new { Amount = g.Sum(x => x.Balance), Late = g.Any(x => x.DueDate < today) })
            .ToListAsync(cancellationToken);
        var customers = await db.Invoices.AsNoTracking().Where(i => i.RepId == me && i.Status == InvoiceStatus.Posted && i.InvoiceDate >= today.AddDays(-60))
            .Select(i => i.CustomerId).Distinct().CountAsync(cancellationToken);

        return new MySalesDay(
            await field.HasOpenTripAsync(me, cancellationToken), visit?.CustomerId, visit?.CustomerName, visit?.CheckInAtUtc,
            posted.Count, posted.Sum(i => i.Total), posted.Where(i => i.PaymentType == PaymentType.Cash).Sum(i => i.Total),
            posted.Where(i => i.PaymentType == PaymentType.Credit).Sum(i => i.Total), receipts.Sum(r => r.Amount),
            receipts.Where(r => r.Method == PaymentMethod.Cash).Sum(r => r.Amount), invoices.Count(i => i.Status == InvoiceStatus.PendingApproval),
            posted.Sum(i => i.Margin), recent,
            todayNet, dailyTarget, monthBefore + todayNet, target?.AmountTarget ?? 0, workDaysLeft,
            due.Sum(d => d.Amount) + receipts.Sum(r => r.Amount), due.Count(d => d.Late), customers);
    }
}

public sealed record PendingInvoice(
    Guid Id, Guid CustomerId, string CustomerCode, string CustomerName, Guid RepId, string RepName, PaymentType PaymentType, ApprovalReasons Reasons,
    decimal Total, decimal Margin, decimal CreditLimit, decimal OpenBalance, decimal RepMaxDiscount, decimal MaxManualDiscount, int LinesCount,
    DateTime CreatedAtUtc, bool CanDecide);

public sealed record GetPendingInvoicesQuery : IQuery<IReadOnlyList<PendingInvoice>>;

internal sealed class GetPendingInvoicesHandler(ISalesDbContext db, SalesAccess access) : IQueryHandler<GetPendingInvoicesQuery, IReadOnlyList<PendingInvoice>>
{
    public async Task<Result<IReadOnlyList<PendingInvoice>>> Handle(GetPendingInvoicesQuery query, CancellationToken cancellationToken)
    {
        var me = access.UserId;
        var canDecide = access.CanDecide;
        return await db.Invoices.AsNoTracking()
            .Where(i => i.Status == InvoiceStatus.PendingApproval)
            .OrderBy(i => i.CreatedAtUtc)
            .Select(i => new PendingInvoice(
                i.Id, i.CustomerId, i.CustomerCode, i.CustomerName, i.RepId, i.RepName, i.PaymentType, i.ApprovalReasons, i.Total, i.NetAmount - i.CostAmount,
                i.CreditLimitAtSale, i.OpenBalanceAtSale, i.RepMaxDiscountAtSale, i.Lines.Max(l => l.ManualDiscountPercent), i.Lines.Count, i.CreatedAtUtc,
                canDecide && i.RepId != me))
            .ToListAsync(cancellationToken);
    }
}
