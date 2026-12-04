using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Catalog.Domain.Categories;
using SmartRep.Catalog.Domain.Discounts;
using SmartRep.Catalog.Domain.PriceLists;
using SmartRep.Catalog.Domain.Products;

namespace SmartRep.Catalog.Application.Abstractions;

/// <summary>
/// جداول وحدة المنتجات والأسعار التي تحتاجها حالات الاستخدام.
/// كل الاستعلامات تمر تلقائياً بمرشح الشركة ومرشح الحذف المنطقي.
/// </summary>
public interface ICatalogDbContext : IUnitOfWork
{
    DbSet<ProductCategory> ProductCategories { get; }

    DbSet<Product> Products { get; }

    DbSet<PriceList> PriceLists { get; }

    DbSet<PriceListLine> PriceListLines { get; }

    DbSet<DiscountRule> DiscountRules { get; }
}
