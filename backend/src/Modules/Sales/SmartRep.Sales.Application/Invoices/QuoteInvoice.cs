using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.Sales.Domain;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Invoices;

// عرض السعر اللحظي: نفس محرك الترحيل بلا حفظ، فيرى المندوب الأثر قبل الضغط على «ترحيل»

public sealed record QuoteLine(
    Guid ProductId, string Code, string Name, string Unit, decimal Quantity, decimal ListPrice, decimal MinPrice, decimal AutoDiscountPercent,
    string? AutoRuleName, decimal ManualDiscountPercent, decimal DiscountPercent, decimal UnitPrice, decimal NetAmount, decimal TaxAmount,
    decimal LineTotal, decimal Available, bool Shortage, bool BelowMinPrice, bool ExceedsDiscount, [property: CostData] decimal Margin);

/// <summary>
/// OpenBalance: الرصيد الذي يُقاس عليه الحد (للآجل: رصيد الـ ERP + غير المنعكس فيه أو المحلي، F7.5)؛ PendingCredit: الآجل المعلّق؛
/// BalanceAfter للآجل = كلاهما + الفاتورة، وعليه يُقاس الحد (F7.4). CreditSource مصدر الرصيد (None للنقدي، وUnavailable يمنع الآجل).
/// </summary>
public sealed record InvoiceQuote(
    IReadOnlyList<QuoteLine> Lines, decimal Gross, decimal Discount, decimal Net, decimal Tax, decimal Total, [property: CostData] decimal Cost, [property: CostData] decimal Margin,
    decimal CreditLimit, decimal OpenBalance, decimal BalanceAfter, bool ExceedsCredit, bool ExceedsDiscount, bool RequiresApproval,
    IReadOnlyList<string> Blocking, decimal PendingCredit = 0, string CreditSource = "None", DateTime? CreditAsOfUtc = null);

public sealed record QuoteInvoiceQuery(Guid CustomerId, PaymentType PaymentType, IReadOnlyList<SaleLineInput> Lines) : IQuery<InvoiceQuote>;

internal sealed class QuoteInvoiceHandler(
    ISalesDbContext db, SalesAccess access, SalesClock clock, CustomerProfiles customers, InvoicePricer pricer, IVanStock van, IPolicyProvider policies,
    CreditPositions credits)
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
        var blocking = new List<string>();
        var creditSource = "None";
        DateTime? creditAsOf = null;
        decimal balance;
        if (query.PaymentType == PaymentType.Credit)
        {
            var basis = await credits.GetBaseAsync(profile.Value, cancellationToken);
            if (basis.IsSuccess)
            {
                balance = await credits.BalanceAsync(profile.Value.Id, basis.Value, cancellationToken);
                creditSource = basis.Value.Source.ToString();
                creditAsOf = basis.Value.AsOfUtc;
            }
            else
            {
                balance = await Receivables.BalanceAsync(db, profile.Value.Id, cancellationToken);
                creditSource = "Unavailable";
                blocking.Add(basis.Error.Message);
            }
        }
        else
        {
            balance = await Receivables.BalanceAsync(db, profile.Value.Id, cancellationToken);
        }

        var pendingCredit = await SalesCommitments.PendingCreditAsync(db, profile.Value.Id, cancellationToken);
        if (lines.Count == 0)
        {
            return new InvoiceQuote([], 0, 0, 0, 0, 0, 0, 0, profile.Value.CreditLimit, balance, balance, false, false, false, blocking, pendingCredit, creditSource, creditAsOf);
        }

        var priced = await pricer.PriceAsync(profile.Value.PriceListId, lines, clock.Today, cancellationToken);
        if (priced.IsFailure)
        {
            return priced.Error;
        }

        var stock = await van.GetBalancesAsync(access.UserId, cancellationToken);
        var reserved = await SalesCommitments.ReservedAsync(db, access.UserId, null, cancellationToken);
        var maxDiscount = await policies.GetDecimalAsync(PolicyKeys.RepMaxDiscountPercent, 5, cancellationToken);
        var rows = priced.Value.Lines.Select(l =>
        {
            var available = SalesCommitments.Available(stock, reserved, l.Product.ProductId);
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
        var exposureAfter = balance + pendingCredit + total;
        var exceedsCredit = query.PaymentType == PaymentType.Credit && exposureAfter > profile.Value.CreditLimit;
        var exceedsDiscount = rows.Any(r => r.ExceedsDiscount);
        var cost = priced.Value.Lines.Sum(l => l.CostAmount);
        var net = rows.Sum(r => r.NetAmount);

        return new InvoiceQuote(
            rows, priced.Value.Lines.Sum(l => l.GrossAmount), priced.Value.Lines.Sum(l => l.DiscountAmount), net, rows.Sum(r => r.TaxAmount), total,
            cost, net - cost, profile.Value.CreditLimit, balance, query.PaymentType == PaymentType.Credit ? exposureAfter : balance,
            exceedsCredit, exceedsDiscount, exceedsCredit || exceedsDiscount, blocking, pendingCredit, creditSource, creditAsOf);
    }
}
