using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain.Orders;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

/// <summary>معاينة الطلبية قبل إدخالها: صافي ربحها المتوقع ووضعها الائتماني، وهل ستحتاج اعتماداً ولماذا.</summary>
public sealed record PreviewPartnerOrderQuery(Guid PartnerId, IReadOnlyList<OrderLineRequest> Lines) : IQuery<OrderPreview>;

public sealed record OrderPreview(
    [property: CostData] OrderProfitPreview Profit, decimal Total, decimal OpenBalance, decimal Exposure, decimal CreditLimit, bool CreditHold, bool NeedsApproval, IReadOnlyList<string> Reasons);

/// <summary>أسطر الطلبية بالشكل الذي تحتاجه معاينة الربحية (من الطلبية المسعّرة نفسها، فلا يختلف رقم).</summary>
internal static class OrderPreviewing
{
    public static async Task<OrderProfitPreview> PreviewAsync(IProfitPreview profit, PartnerOrder order, PartnerSnapshot partner, CancellationToken cancellationToken) =>
        await profit.PreviewPartnerOrderAsync(new PartnerOrderPreviewRequest(
            partner.CompanyId, partner.Id, order.OrderDate, order.TermDays, order.Total,
            order.Lines.Select(l => new PreviewLine(l.ProductId, l.ProductName, l.Category, l.Quantity, l.Gross, l.TradeDiscount, l.Net, l.CostAmount)).ToList(),
            partner.Tiers), cancellationToken);

    public static List<string> Reasons(PartnerSnapshot partner, decimal exposure, OrderProfitPreview profit)
    {
        var reasons = new List<string>();
        if (partner.CreditHold)
        {
            reasons.Add($"ائتمان الشريك مجمَّد بتوصية معتمدة (FR-31): الرصيد المفتوح مع الطلبية {exposure:N0}");
        }
        else if (partner.CreditLimit > 0 && exposure > partner.CreditLimit)
        {
            reasons.Add($"تتجاوز الحد الائتماني: الرصيد المفتوح مع الطلبية {exposure:N0} مقابل حد {partner.CreditLimit:N0}");
        }

        if (profit.Loss)
        {
            reasons.Add($"طلبية غير مربحة للشركة: صافي الربح المتوقع {profit.NetProfit:N0} — {profit.Summary}");
        }

        return reasons;
    }
}

internal sealed class PreviewPartnerOrderHandler(
    IDistributionDbContext db, PartnerProfiles partners, ICatalogDirectory catalog, IWarehouseStock stock, IProfitPreview profit, DistributionAccess access, DistributionClock clock)
    : IQueryHandler<PreviewPartnerOrderQuery, OrderPreview>
{
    public async Task<Result<OrderPreview>> Handle(PreviewPartnerOrderQuery query, CancellationToken cancellationToken)
    {
        var partner = await partners.GetAsync(query.PartnerId, clock.Today, true, cancellationToken);
        if (partner.IsFailure)
        {
            return partner.Error;
        }

        var p = partner.Value;
        var priced = await OrderPricing.PriceAsync(catalog, query.Lines, clock.Today, cancellationToken);
        if (priced.IsFailure)
        {
            return priced.Error;
        }

        var warehouse = await stock.GetBranchWarehouseAsync(p.BranchId, cancellationToken);
        var open = await db.Orders.Where(o => o.PartnerId == p.Id && o.Status == PartnerOrderStatus.Posted).SumAsync(o => (decimal?)o.Balance, cancellationToken) ?? 0;
        var draft = PartnerOrder.Create(p, warehouse?.Id ?? Guid.Empty, priced.Value, open, clock.Today, access.Me, null);
        if (draft.IsFailure)
        {
            return draft.Error;
        }

        var preview = await OrderPreviewing.PreviewAsync(profit, draft.Value, p, cancellationToken);
        var reasons = OrderPreviewing.Reasons(p, draft.Value.ExposureAtCreation, preview);
        return new OrderPreview(preview, draft.Value.Total, open, draft.Value.ExposureAtCreation, p.CreditLimit, p.CreditHold, reasons.Count > 0, reasons);
    }
}
