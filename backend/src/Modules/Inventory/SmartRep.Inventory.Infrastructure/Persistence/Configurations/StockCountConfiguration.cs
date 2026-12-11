using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;

namespace SmartRep.Inventory.Infrastructure.Persistence.Configurations;

internal sealed class StockCountConfiguration : IEntityTypeConfiguration<StockCount>
{
    public void Configure(EntityTypeBuilder<StockCount> builder)
    {
        builder.ToTable("Counts");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Number).HasMaxLength(40).IsRequired();
        builder.Property(c => c.LocationName).HasMaxLength(120).IsRequired();
        builder.Property(c => c.CountedByName).HasMaxLength(200).IsRequired();
        builder.Property(c => c.ReviewedByName).HasMaxLength(200);
        builder.Property(c => c.ReviewNote).HasMaxLength(500);
        builder.Property(c => c.Notes).HasMaxLength(500);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(c => new { c.CompanyId, c.Number }).IsUnique();
        builder.HasIndex(c => new { c.LocationId, c.Status });
        builder.HasMany(c => c.Lines).WithOne().HasForeignKey(l => l.StockCountId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
