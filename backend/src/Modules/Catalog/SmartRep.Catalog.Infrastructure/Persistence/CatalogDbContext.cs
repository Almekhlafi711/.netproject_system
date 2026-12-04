using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Catalog.Application.Abstractions;
using SmartRep.Catalog.Domain.Categories;
using SmartRep.Catalog.Domain.Discounts;
using SmartRep.Catalog.Domain.PriceLists;
using SmartRep.Catalog.Domain.Products;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Catalog.Infrastructure.Persistence;

/// <summary>
/// قاعدة بيانات وحدة المنتجات والأسعار (schema: catalog). إعداد كل جدول في ملفه تحت Configurations.
/// المنتجات والأسعار بيانات مرجعية على مستوى الشركة: كل مستخدم تجاري يرى أصناف شركته كلها،
/// أما المستخدم الإداري (نطاق None) فلا يرى شيئاً (BR-03).
/// </summary>
public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options, ICurrentUser currentUser)
    : ModuleDbContext(options, currentUser), ICatalogDbContext
{
    public const string SchemaName = "catalog";

    public override string Schema => SchemaName;

    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<PriceList> PriceLists => Set<PriceList>();

    public DbSet<PriceListLine> PriceListLines => Set<PriceListLine>();

    public DbSet<DiscountRule> DiscountRules => Set<DiscountRule>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ProductCategory>().HasQueryFilter(
            QueryFilters.DataScope, c => c.CompanyId == ScopeCompanyId && CurrentScopeLevel != ScopeLevel.None);
        modelBuilder.Entity<Product>().HasQueryFilter(
            QueryFilters.DataScope, p => p.CompanyId == ScopeCompanyId && CurrentScopeLevel != ScopeLevel.None);
        modelBuilder.Entity<PriceList>().HasQueryFilter(
            QueryFilters.DataScope, l => l.CompanyId == ScopeCompanyId && CurrentScopeLevel != ScopeLevel.None);
        modelBuilder.Entity<DiscountRule>().HasQueryFilter(
            QueryFilters.DataScope, r => r.CompanyId == ScopeCompanyId && CurrentScopeLevel != ScopeLevel.None);
    }
}
