using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;

namespace SmartRep.Inventory.Infrastructure.Persistence.Configurations;

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        // F5.3: لا حركة صفرية، والتعديل والحذف ممنوعان بمشغّل في القاعدة (Migration F5_3_InventoryGuards)
        builder.ToTable("Movements", t => t.HasCheckConstraint("CK_Movements_Quantity", "[Quantity] <> 0"));
        builder.HasKey(m => m.Id);
        builder.Property(m => m.ProductCode).HasMaxLength(30).IsRequired();
        builder.Property(m => m.ProductName).HasMaxLength(200).IsRequired();
        builder.Property(m => m.DocumentKind).HasMaxLength(20).IsRequired();
        builder.Property(m => m.DocumentNumber).HasMaxLength(40).IsRequired();
        builder.Property(m => m.ByName).HasMaxLength(200).IsRequired();
        builder.Property(m => m.Type).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(m => new { m.LocationId, m.ProductId, m.OccurredAtUtc });
        builder.HasIndex(m => new { m.DocumentId });
        builder.HasIndex(m => new { m.CompanyId, m.OccurredAtUtc });

        // F5.5: سطر فرق الاستلام يُرحَّل مرة واحدة لكل موقع وصنف، ولو تكرر التنفيذ (حدث مُعاد أو إعادة متزامنة)
        builder.HasIndex(m => new { m.DocumentId, m.LocationId, m.ProductId })
            .IsUnique()
            .HasFilter("[DocumentKind] = N'TransferVariance'")
            .HasDatabaseName("UX_Movements_TransferVarianceOnce");
    }
}
