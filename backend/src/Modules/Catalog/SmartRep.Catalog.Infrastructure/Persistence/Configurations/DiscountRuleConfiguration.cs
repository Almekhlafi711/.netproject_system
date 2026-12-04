using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Catalog.Domain.Discounts;
using SmartRep.Catalog.Domain.Products;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Catalog.Infrastructure.Persistence.Configurations;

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
