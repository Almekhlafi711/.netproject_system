using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Catalog.Domain.Products;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Catalog.Infrastructure.Persistence.Configurations;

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
        builder.Property(p => p.Name).HasMaxLength(Product.NameMaxLength).IsRequired();
        builder.Property(p => p.Barcode).HasMaxLength(50);
        builder.Property(p => p.CategoryCode).HasMaxLength(Product.CodeMaxLength);
        builder.Property(p => p.Category).HasMaxLength(Product.CategoryMaxLength).IsRequired();
        builder.Property(p => p.Brand).HasMaxLength(80);
        builder.Property(p => p.Unit).HasMaxLength(30).IsRequired();

        // الأصناف لا تُحذف (تُوقف فقط)، لذا الرمز فريد داخل الشركة دون شرط
        builder.HasIndex(p => new { p.CompanyId, p.Code }).IsUnique();
        builder.HasIndex(p => new { p.CompanyId, p.Category });

        // أصناف الفئة حين يتغير اسمها في الـ ERP
        builder.HasIndex(p => new { p.CompanyId, p.CategoryCode });
        builder.HasIndex(p => p.Barcode);
    }
}
