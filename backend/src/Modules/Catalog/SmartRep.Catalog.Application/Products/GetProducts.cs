using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Catalog.Application.Abstractions;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Catalog.Application.Products;

/// <summary>
/// صنف في القائمة (FR-04) مع سعر القائمة الافتراضية، ومصدره وآخر مزامنة. التكلفة والهامش لمن يرى التكلفة فقط
/// (<see cref="CostVisibility"/>)، فيرى مدير المبيعات فوراً الأصناف ذات الهامش الضعيف ولا يراها المندوب.
/// </summary>
public sealed record ProductResponse(
    Guid Id,
    string Code,
    string Name,
    string? Barcode,
    string? CategoryCode,
    string Category,
    string? Brand,
    string Unit,
    int PackSize,
    decimal? StandardCost,
    decimal TaxRate,
    bool IsActive,
    decimal? DefaultPrice,
    decimal? MarginPercent,
    string? SourceSystem,
    DateTime? SyncedAtUtc);

public sealed record GetProductsQuery(PageRequest Page, string? Category, bool? Active) : IQuery<PagedResult<ProductResponse>>;

internal sealed class GetProductsHandler(ICatalogDbContext db, ICurrentUser currentUser) : IQueryHandler<GetProductsQuery, PagedResult<ProductResponse>>
{
    public async Task<Result<PagedResult<ProductResponse>>> Handle(GetProductsQuery query, CancellationToken cancellationToken)
    {
        var products = db.Products.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Category))
        {
            products = products.Where(p => p.Category == query.Category);
        }

        if (query.Active is { } active)
        {
            products = products.Where(p => p.IsActive == active);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            products = products.Where(p => p.Name.Contains(term) || p.Code.Contains(term) || (p.Barcode != null && p.Barcode == term));
        }

        // سعر القائمة الافتراضية (إن وجدت) بربط يساري داخل نفس الوحدة
        var defaultList = db.PriceLists.Where(l => l.IsDefault).Select(l => (Guid?)l.Id);
        var rows = from p in products
                   from line in db.PriceListLines.Where(l => l.ProductId == p.Id && l.PriceListId == defaultList.FirstOrDefault()).DefaultIfEmpty()
                   select new { p, Price = (decimal?)line!.Price };

        var total = await rows.CountAsync(cancellationToken);
        var items = await rows
            .OrderBy(r => r.p.Category).ThenBy(r => r.p.Name)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .ToListAsync(cancellationToken);

        var cost = currentUser.CanSeeCost();
        var result = items.Select(r => new ProductResponse(
            r.p.Id, r.p.Code, r.p.Name, r.p.Barcode, r.p.CategoryCode, r.p.Category, r.p.Brand, r.p.Unit, r.p.PackSize,
            cost ? r.p.StandardCost : null, r.p.TaxRate, r.p.IsActive, r.Price, cost ? Margin.Of(r.Price, r.p.StandardCost) : null,
            r.p.SourceSystem, r.p.SyncedAtUtc)).ToList();

        return new PagedResult<ProductResponse>(result, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}
