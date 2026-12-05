using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain.Orders;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

public sealed record CatalogItem(Guid ProductId, string Code, string Name, string Category, string Unit, decimal Price, decimal TaxRate, decimal Available);

public sealed record OrderCatalog(
    Guid PartnerId, string PartnerName, string Kind, decimal TradeDiscountPercent, int TermDays, decimal CreditLimit, decimal OpenBalance, decimal AvailableCredit,
    string? WarehouseName, IReadOnlyList<CatalogItem> Items, IReadOnlyList<IncentiveTierView> Tiers, decimal MonthQuantity);

public sealed record IncentiveTierView(decimal MinQuantity, decimal BonusPercent);

public sealed record GetOrderCatalogQuery(Guid PartnerId) : IQuery<OrderCatalog>;

/// <summary>كتالوج الطلبية: أسعار القائمة، ورصيد المستودع، وشروط الشريك وحده المتاح، وكمياته هذا الشهر مقابل شرائح حوافزه.</summary>
internal sealed class GetOrderCatalogHandler(
    IDistributionDbContext db, PartnerProfiles partners, ICatalogDirectory catalog, IWarehouseStock stock, DistributionClock clock)
    : IQueryHandler<GetOrderCatalogQuery, OrderCatalog>
{
    public async Task<Result<OrderCatalog>> Handle(GetOrderCatalogQuery query, CancellationToken cancellationToken)
    {
        var partner = await partners.GetAsync(query.PartnerId, clock.Today, false, cancellationToken);
        if (partner.IsFailure)
        {
            return partner.Error;
        }

        var p = partner.Value;
        var warehouse = await stock.GetBranchWarehouseAsync(p.BranchId, cancellationToken);
        var balances = warehouse is null ? new Dictionary<Guid, decimal>() : await stock.GetBalancesAsync(warehouse.Id, cancellationToken);
        var (_, prices) = await catalog.GetPricesAsync(null, null, clock.Today, cancellationToken);
        var open = await db.Orders.Where(o => o.PartnerId == p.Id && o.Status == PartnerOrderStatus.Posted).SumAsync(o => (decimal?)o.Balance, cancellationToken) ?? 0;
        var month = new DateOnly(clock.Today.Year, clock.Today.Month, 1);
        var monthQty = await db.OrderLines
            .Where(l => db.Orders.Any(o => o.Id == l.OrderId && o.PartnerId == p.Id && o.Status == PartnerOrderStatus.Posted && o.OrderDate >= month))
            .SumAsync(l => (decimal?)(l.Quantity - l.ReturnedQuantity), cancellationToken) ?? 0;

        return new OrderCatalog(
            p.Id, p.Name, p.Kind, p.TradeDiscountPercent, p.PaymentTermDays, p.CreditLimit, open, p.CreditLimit > 0 ? p.CreditLimit - open : 0, warehouse?.Name,
            prices.OrderBy(x => x.Category).ThenBy(x => x.Code)
                .Select(x => new CatalogItem(x.ProductId, x.Code, x.Name, x.Category, x.Unit, x.Price, x.TaxRate, balances.GetValueOrDefault(x.ProductId))).ToList(),
            p.Tiers.Select(t => new IncentiveTierView(t.MinQuantity, t.BonusPercent)).ToList(), monthQty);
    }
}
