using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Inventory.Domain.Variances;

namespace SmartRep.Inventory.Infrastructure.Persistence.Configurations;

internal sealed class TransferVarianceLineConfiguration : IEntityTypeConfiguration<TransferVarianceLine>
{
    public void Configure(EntityTypeBuilder<TransferVarianceLine> builder)
    {
        builder.ToTable("TransferVarianceLines");

        // النقص والزيادة منفصلان، ولا يجتمعان في سطر، والفرق لا يكون صفراً
        builder.HasCheck(
            "Quantities",
            "[Dispatched] >= 0 AND [Reported] >= 0 AND [Shortage] >= 0 AND [Overage] >= 0 AND ([Shortage] = 0 OR [Overage] = 0) AND [Shortage] + [Overage] > 0 AND [UnitCost] >= 0");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.ProductCode).HasMaxLength(30).IsRequired();
        builder.Property(l => l.ProductName).HasMaxLength(200).IsRequired();
        builder.Property(l => l.Reason).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Place).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Condition).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.ClaimedAgainst).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Attribution).HasConversion<string>().HasMaxLength(30);
        builder.Ignore(l => l.Value);
        builder.Ignore(l => l.Product);
        builder.HasIndex(l => new { l.TransferVarianceId, l.ProductId }).IsUnique();
    }
}
