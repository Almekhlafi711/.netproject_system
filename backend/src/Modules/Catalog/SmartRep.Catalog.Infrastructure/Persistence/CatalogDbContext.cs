using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Catalog.Application.Abstractions;
using SmartRep.Catalog.Domain.Discounts;
using SmartRep.Catalog.Domain.PriceLists;
using SmartRep.Catalog.Domain.Products;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Catalog.Infrastructure.Persistence;

/// <summary>
/// قاعدة بيانات وحدة المنتجات والأسعار (schema: catalog).
/// المنتجات والأسعار بيانات مرجعية على مستوى الشركة: كل مستخدم تجاري يرى أصناف شركته كلها،
/// أما المستخدم الإداري (نطاق None) فلا يرى شيئاً (BR-03).
/// </summary>
public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options, ICurrentUser currentUser)
    : ModuleDbContext(options, currentUser), ICatalogDbContext
{
    public const string SchemaName = "catalog";

    public override string Schema => SchemaName;

    public DbSet<Product> Products => Set<Product>();

    public DbSet<PriceList> PriceLists => Set<PriceList>();

    public DbSet<PriceListLine> PriceListLines => Set<PriceListLine>();

    public DbSet<DiscountRule> DiscountRules => Set<DiscountRule>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Product>().HasQueryFilter(
            QueryFilters.DataScope, p => p.CompanyId == ScopeCompanyId && CurrentScopeLevel != ScopeLevel.None);
        modelBuilder.Entity<PriceList>().HasQueryFilter(
            QueryFilters.DataScope, l => l.CompanyId == ScopeCompanyId && CurrentScopeLevel != ScopeLevel.None);
        modelBuilder.Entity<DiscountRule>().HasQueryFilter(
            QueryFilters.DataScope, r => r.CompanyId == ScopeCompanyId && CurrentScopeLevel != ScopeLevel.None);
    }
}

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Products");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("StandardCost", "[StandardCost] >= 0");
        builder.HasCheck("TaxRate", "[TaxRate] BETWEEN 0 AND 100");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Code).HasMaxLength(Product.CodeMaxLength).IsRequired();
        builder.Property(p => p.Name).HasMaxLength(200).IsRequired();
        builder.Property(p => p.Barcode).HasMaxLength(50);
        builder.Property(p => p.Category).HasMaxLength(80).IsRequired();
        builder.Property(p => p.Brand).HasMaxLength(80);
        builder.Property(p => p.Unit).HasMaxLength(30).IsRequired();

        // الأصناف لا تُحذف (تُوقف فقط)، لذا الرمز فريد داخل الشركة دون شرط
        builder.HasIndex(p => new { p.CompanyId, p.Code }).IsUnique();
        builder.HasIndex(p => new { p.CompanyId, p.Category });
        builder.HasIndex(p => p.Barcode);
    }
}

internal sealed class PriceListConfiguration : IEntityTypeConfiguration<PriceList>
{
    public void Configure(EntityTypeBuilder<PriceList> builder)
    {
        builder.ToTable("PriceLists");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Period", "[ValidTo] IS NULL OR [ValidTo] >= [ValidFrom]");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Code).HasMaxLength(20).IsRequired();
        builder.Property(l => l.Name).HasMaxLength(120).IsRequired();
        builder.Property(l => l.Currency).HasMaxLength(3).IsRequired();
        builder.HasIndex(l => new { l.CompanyId, l.Code }).IsUnique();

        // الأسطر لا تُعدَّل إلا عبر القائمة (جذر التجميع)
        builder.HasMany(l => l.Lines).WithOne().HasForeignKey(x => x.PriceListId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(l => l.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class PriceListLineConfiguration : IEntityTypeConfiguration<PriceListLine>
{
    public void Configure(EntityTypeBuilder<PriceListLine> builder)
    {
        builder.ToTable("PriceListLines");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Price", "[Price] >= 0 AND [MinPrice] >= 0 AND [MinPrice] <= [Price]");
        builder.HasKey(l => l.Id);
        builder.HasOne<Product>().WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(l => new { l.PriceListId, l.ProductId }).IsUnique();
    }
}

internal sealed class DiscountRuleConfiguration : IEntityTypeConfiguration<DiscountRule>
{
    public void Configure(EntityTypeBuilder<DiscountRule> builder)
    {
        builder.ToTable("DiscountRules");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("DiscountPercent", "[DiscountPercent] > 0 AND [DiscountPercent] <= 100");
        builder.HasCheck("MinQuantity", "[MinQuantity] > 0");
        builder.HasCheck("Period", "[ValidTo] IS NULL OR [ValidTo] >= [ValidFrom]");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Name).HasMaxLength(120).IsRequired();
        builder.Property(r => r.Category).HasMaxLength(80);
        builder.Property(r => r.Target).HasConversion<string>().HasMaxLength(20);
        builder.HasOne<Product>().WithMany().HasForeignKey(r => r.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => new { r.CompanyId, r.IsActive });
    }
}
