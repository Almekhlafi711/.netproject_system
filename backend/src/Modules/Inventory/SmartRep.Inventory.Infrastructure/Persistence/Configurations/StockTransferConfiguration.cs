using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;

namespace SmartRep.Inventory.Infrastructure.Persistence.Configurations;

internal sealed class StockTransferConfiguration : IEntityTypeConfiguration<StockTransfer>
{
    public void Configure(EntityTypeBuilder<StockTransfer> builder)
    {
        builder.ToTable("Transfers");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Number).HasMaxLength(40).IsRequired();
        builder.Property(t => t.FromName).HasMaxLength(120).IsRequired();
        builder.Property(t => t.ToName).HasMaxLength(120).IsRequired();
        builder.Property(t => t.DispatchedByName).HasMaxLength(200).IsRequired();
        builder.Property(t => t.ReceivedByName).HasMaxLength(200);
        builder.Property(t => t.SettledByName).HasMaxLength(200);
        builder.Property(t => t.ReceiveNote).HasMaxLength(500);
        builder.Property(t => t.Notes).HasMaxLength(500);
        builder.Property(t => t.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
        builder.Ignore(t => t.VarianceQuantity);
        builder.HasIndex(t => new { t.CompanyId, t.Number }).IsUnique();
        builder.HasIndex(t => new { t.ToLocationId, t.Status });
        builder.HasMany(t => t.Lines).WithOne().HasForeignKey(l => l.StockTransferId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
