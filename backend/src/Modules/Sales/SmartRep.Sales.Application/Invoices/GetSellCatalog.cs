using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Invoices;

// كتالوج البيع (نقطة البيع الميدانية)

public sealed record SellRule(string Name, decimal MinQuantity, decimal Percent);

/// <summary>VanQuantity: المتاح للبيع بعد حجز الفواتير المعلّقة (D7.2)؛ ReservedQuantity: المحجوز منها، فالرصيد الفعلي مجموعهما.</summary>
public sealed record SellItem(
    Guid ProductId, string Code, string Name, string Category, string Unit, int PackSize, decimal Price, decimal MinPrice, decimal TaxRate,
    decimal VanQuantity, decimal MaxDiscountPercent, IReadOnlyList<SellRule> Rules, decimal ReservedQuantity = 0);

/// <summary>
/// Balance: الرصيد الذي يُقاس عليه الحد (F7.5): رصيد الـ ERP + غير المنعكس فيه، أو الذمة المحلية؛ PendingCredit: الآجل المعلّق؛
/// Available: الحد − كليهما (F7.4). CreditSource: Live (لحظي) أو Cached (آخر مسحوب، CreditAsOfUtc وقته) أو Local أو Unavailable
/// (لا لحظي ولا مسحوب خلال 24 ساعة: الآجل ممنوع فـ Available صفر، وBalance الذمة المحلية للعرض).
/// </summary>
public sealed record SellCustomer(
    Guid Id, string Code, string Name, string Segment, string? Phone, string? Address, decimal CreditLimit, int PaymentTermDays,
    decimal Balance, decimal Available, decimal Overdue, int OpenInvoices, string? PriceListName, bool CreditHold = false, string? CreditHoldReason = null,
    decimal PendingCredit = 0, string CreditSource = "Local", DateTime? CreditAsOfUtc = null);

public sealed record SellCatalog(SellCustomer Customer, decimal RepMaxDiscount, bool HasOpenTrip, bool VisitMatches, DateTime? VisitStartedAtUtc, IReadOnlyList<SellItem> Items);

public sealed record GetSellCatalogQuery(Guid CustomerId) : IQuery<SellCatalog>;

internal sealed class GetSellCatalogHandler(
    ISalesDbContext db, SalesAccess access, SalesClock clock, CustomerProfiles customers, ICatalogDirectory catalog, IVanStock van, IFieldDirectory field,
    IPolicyProvider policies, CreditPositions credits) : IQueryHandler<GetSellCatalogQuery, SellCatalog>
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
        var reserved = await SalesCommitments.ReservedAsync(db, access.UserId, null, cancellationToken);
        var pendingCredit = await SalesCommitments.PendingCreditAsync(db, p.Id, cancellationToken);

        var open = await Receivables.OpenInvoices(db, p.Id).Select(i => new { i.Balance, i.DueDate }).ToListAsync(cancellationToken);
        var basis = await credits.GetBaseAsync(p, cancellationToken);
        var balance = basis.IsSuccess
            ? await credits.BalanceAsync(p.Id, basis.Value, cancellationToken)
            : await Receivables.BalanceAsync(db, p.Id, cancellationToken);
        var creditSource = basis.IsSuccess ? basis.Value.Source.ToString() : "Unavailable";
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
                    SalesCommitments.Available(stock, reserved, x.ProductId), maxDiscount, applicable, reserved.GetValueOrDefault(x.ProductId));
            })
            .OrderByDescending(i => i.VanQuantity > 0)
            .ThenBy(i => i.Category, StringComparer.Ordinal)
            .ThenBy(i => i.Name, StringComparer.Ordinal)
            .ToList();

        var visit = await field.GetOpenVisitAsync(access.UserId, cancellationToken);
        var customer = new SellCustomer(
            p.Id, p.Code, p.Name, p.Segment, p.Phone, p.Address, p.CreditLimit, p.PaymentTermDays, balance,
            basis.IsSuccess ? Math.Max(0, p.CreditLimit - balance - pendingCredit) : 0,
            overdue, open.Count, list?.Name, p.CreditHold, p.CreditHoldReason, pendingCredit, creditSource, basis.IsSuccess ? basis.Value.AsOfUtc : null);

        return new SellCatalog(
            customer,
            await policies.GetDecimalAsync(PolicyKeys.RepMaxDiscountPercent, 5, cancellationToken),
            await field.HasOpenTripAsync(access.UserId, cancellationToken),
            visit?.CustomerId == p.Id,
            visit?.CustomerId == p.Id ? visit.CheckInAtUtc : null,
            items);
    }
}
