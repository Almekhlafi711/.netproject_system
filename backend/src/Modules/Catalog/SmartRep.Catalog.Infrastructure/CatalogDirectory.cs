using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Catalog.Infrastructure.Persistence;

namespace SmartRep.Catalog.Infrastructure;

/// <summary>تنفيذ عقد <see cref="ICatalogDirectory"/> للوحدات الأخرى (مرشح الشركة مفعّل).</summary>
internal sealed class CatalogDirectory(CatalogDbContext db) : ICatalogDirectory
{
    public Task<DirectoryPriceList?> GetPriceListAsync(Guid priceListId, CancellationToken cancellationToken) =>
        db.PriceLists.AsNoTracking()
            .Where(l => l.Id == priceListId)
            .Select(l => new DirectoryPriceList(l.Id, l.Code, l.Name, l.IsActive, l.IsDefault))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<DirectoryPriceList>> GetCompanyPriceListsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.PriceLists.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(l => l.CompanyId == companyId)
            .Select(l => new DirectoryPriceList(l.Id, l.Code, l.Name, l.IsActive, l.IsDefault))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, string>> GetPriceListNamesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.PriceLists.AsNoTracking().Where(l => ids.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Name, cancellationToken);

    public async Task<IReadOnlyList<DirectoryProduct>> GetProductsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0
            ? []
            : await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id))
                .Select(p => new DirectoryProduct(p.Id, p.Code, p.Name, p.Category, p.Unit, p.PackSize, p.StandardCost, p.IsActive))
                .ToListAsync(cancellationToken);

    public async Task<(DirectoryPriceList? List, IReadOnlyList<DirectoryPrice> Prices)> GetPricesAsync(
        Guid? priceListId, IReadOnlyCollection<Guid>? productIds, DateOnly date, CancellationToken cancellationToken)
    {
        // قائمة العميل إن كانت نشطة وسارية في التاريخ، وإلا القائمة الافتراضية للشركة
        var lists = db.PriceLists.AsNoTracking().Where(l => l.IsActive && l.ValidFrom <= date && (l.ValidTo == null || l.ValidTo >= date));
        var list = (priceListId is { } id ? await lists.FirstOrDefaultAsync(l => l.Id == id, cancellationToken) : null)
                   ?? await lists.Where(l => l.IsDefault).FirstOrDefaultAsync(cancellationToken);
        if (list is null)
        {
            return (null, []);
        }

        var lines = db.PriceListLines.AsNoTracking().Where(l => l.PriceListId == list.Id);
        if (productIds is { Count: > 0 })
        {
            lines = lines.Where(l => productIds.Contains(l.ProductId));
        }

        var query = from line in lines
                    join product in db.Products.AsNoTracking() on line.ProductId equals product.Id
                    where product.IsActive
                    select new DirectoryPrice(
                        product.Id, product.Code, product.Name, product.Category, product.Unit, product.PackSize,
                        line.Price, line.MinPrice, product.TaxRate, product.StandardCost);

        var prices = await query.ToListAsync(cancellationToken);
        return (new DirectoryPriceList(list.Id, list.Code, list.Name, list.IsActive, list.IsDefault), prices);
    }

    public async Task<IReadOnlyList<DirectoryDiscountRule>> GetDiscountRulesAsync(DateOnly date, CancellationToken cancellationToken) =>
        await db.DiscountRules.AsNoTracking()
            .Where(r => r.IsActive && r.ValidFrom <= date && (r.ValidTo == null || r.ValidTo >= date))
            .Select(r => new DirectoryDiscountRule(r.Id, r.Name, r.Target.ToString(), r.Category, r.ProductId, r.MinQuantity, r.DiscountPercent))
            .ToListAsync(cancellationToken);
}
