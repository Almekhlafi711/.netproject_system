using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Customers.Domain.Partners;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Customers.Infrastructure.Persistence.Configurations;

internal sealed class PartnerConfiguration : IEntityTypeConfiguration<Partner>
{
    public void Configure(EntityTypeBuilder<Partner> builder)
    {
        builder.ToTable("Partners");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("TradeDiscountPercent", "[TradeDiscountPercent] BETWEEN 0 AND 100");
        builder.HasCheck("CreditLimit", "[CreditLimit] >= 0");
        builder.HasCheck("PaymentTermDays", "[PaymentTermDays] >= 0");
        builder.HasCheck("Contract", "[ContractEnd] IS NULL OR [ContractEnd] >= [ContractStart]");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Code).HasMaxLength(20).IsRequired();
        builder.Property(p => p.Name).HasMaxLength(200).IsRequired();
        builder.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.ContactPerson).HasMaxLength(120);
        builder.Property(p => p.Phone).HasMaxLength(30);
        builder.Property(p => p.City).HasMaxLength(80);
        builder.Property(p => p.Address).HasMaxLength(300);
        builder.Property(p => p.Notes).HasMaxLength(1000);
        builder.Property(p => p.CreditHoldReason).HasMaxLength(300);
        builder.HasIndex(p => new { p.CompanyId, p.Code }).IsUnique();

        builder.HasMany(p => p.Tiers).WithOne().HasForeignKey(t => t.PartnerId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Tiers).HasField("_tiers").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
