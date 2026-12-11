using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;

namespace SmartRep.Inventory.Infrastructure.Persistence.Configurations;

internal sealed class StockLocationConfiguration : IEntityTypeConfiguration<StockLocation>
{
    public void Configure(EntityTypeBuilder<StockLocation> builder)
    {
        builder.ToTable("Locations");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Code).HasMaxLength(20).IsRequired();
        builder.Property(l => l.Name).HasMaxLength(120).IsRequired();
        builder.Property(l => l.RepName).HasMaxLength(200);
        builder.Property(l => l.PlateNumber).HasMaxLength(20);
        builder.Property(l => l.Kind).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(l => new { l.CompanyId, l.Code }).IsUnique();
        builder.HasIndex(l => l.RepId);
    }
}
