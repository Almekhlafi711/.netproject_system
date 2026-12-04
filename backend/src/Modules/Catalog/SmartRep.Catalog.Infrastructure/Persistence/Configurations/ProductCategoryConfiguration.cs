using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Catalog.Domain.Categories;

namespace SmartRep.Catalog.Infrastructure.Persistence.Configurations;

internal sealed class ProductCategoryConfiguration : IEntityTypeConfiguration<ProductCategory>
{
    public void Configure(EntityTypeBuilder<ProductCategory> builder)
    {
        builder.ToTable("ProductCategories");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Code).HasMaxLength(ProductCategory.CodeMaxLength).IsRequired();
        builder.Property(c => c.Name).HasMaxLength(ProductCategory.NameMaxLength).IsRequired();

        // الفئات لا تُحذف (تُوقف في الـ ERP)، فالرمز فريد داخل الشركة دون شرط
        builder.HasIndex(c => new { c.CompanyId, c.Code }).IsUnique();
    }
}
