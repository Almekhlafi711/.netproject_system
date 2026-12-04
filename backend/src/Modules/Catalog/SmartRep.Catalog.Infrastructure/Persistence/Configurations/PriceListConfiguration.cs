using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Catalog.Domain.PriceLists;
using SmartRep.Catalog.Domain.Products;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Catalog.Infrastructure.Persistence.Configurations;

internal sealed class PriceListConfiguration : IEntityTypeConfiguration<PriceList>
{
    public void Configure(EntityTypeBuilder<PriceList> builder)
    {
        builder.ToTable("PriceLists");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Period", "[ValidTo] IS NULL OR [ValidTo] >= [ValidFrom]");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Code).HasMaxLength(PriceList.CodeMaxLength).IsRequired();
        builder.Property(l => l.Name).HasMaxLength(PriceList.NameMaxLength).IsRequired();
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
