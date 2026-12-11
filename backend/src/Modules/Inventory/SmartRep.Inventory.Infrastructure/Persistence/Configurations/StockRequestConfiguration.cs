using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;

namespace SmartRep.Inventory.Infrastructure.Persistence.Configurations;

internal sealed class StockRequestConfiguration : IEntityTypeConfiguration<StockRequest>
{
    public void Configure(EntityTypeBuilder<StockRequest> builder)
    {
        builder.ToTable("Requests");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Number).HasMaxLength(40).IsRequired();
        builder.Property(r => r.RepName).HasMaxLength(200).IsRequired();
        builder.Property(r => r.VanName).HasMaxLength(120).IsRequired();
        builder.Property(r => r.WarehouseName).HasMaxLength(120).IsRequired();
        builder.Property(r => r.Notes).HasMaxLength(500);
        builder.Property(r => r.RejectReason).HasMaxLength(500);
        builder.Property(r => r.HandledByName).HasMaxLength(200);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(r => new { r.CompanyId, r.Number }).IsUnique();
        builder.HasIndex(r => new { r.RepId, r.Status });
        builder.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.StockRequestId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
