using SmartRep.Application.Abstractions.Directory;
using SmartRep.Distribution.Domain;
using SmartRep.Distribution.Domain.Orders;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

/// <summary>تسعير بقائمة الأسعار الافتراضية السارية؛ التكلفة المعيارية للصنف تُثبَّت على السطر (BR-15).</summary>
internal static class OrderPricing
{
    public static async Task<Result<IReadOnlyList<PricedOrderLine>>> PriceAsync(
        ICatalogDirectory catalog, IReadOnlyList<OrderLineRequest> lines, DateOnly date, CancellationToken cancellationToken)
    {
        var input = lines.Where(l => l.Quantity > 0).ToList();
        if (input.Count == 0)
        {
            return DistributionErrors.EmptyLines;
        }

        if (input.Select(l => l.ProductId).Distinct().Count() != input.Count)
        {
            return DistributionErrors.DuplicateLines;
        }

        var (_, prices) = await catalog.GetPricesAsync(null, input.Select(l => l.ProductId).ToList(), date, cancellationToken);
        if (prices.Count != input.Count)
        {
            return DistributionErrors.UnknownProducts;
        }

        return input.Select(l =>
        {
            var p = prices.First(x => x.ProductId == l.ProductId);
            return new PricedOrderLine(p.ProductId, p.Code, p.Name, p.Category, p.Unit, l.Quantity, p.Price, p.TaxRate, p.StandardCost);
        }).ToList();
    }
}
