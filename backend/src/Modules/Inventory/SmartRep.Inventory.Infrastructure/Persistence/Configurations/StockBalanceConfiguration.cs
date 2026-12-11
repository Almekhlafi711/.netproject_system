using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;

namespace SmartRep.Inventory.Infrastructure.Persistence.Configurations;

internal sealed class StockBalanceConfiguration : IEntityTypeConfiguration<StockBalance>
{
    public void Configure(EntityTypeBuilder<StockBalance> builder)
    {
        // F5.3: الرصيد لا يكون سالباً ولو تجاوز مسارٌ الدفتر
        builder.ToTable("Balances", t => t.HasCheckConstraint("CK_Balances_Quantity", "[Quantity] >= 0"));
        builder.HasKey(b => b.Id);

        // رصيد واحد لكل صنف في كل موقع
        builder.HasIndex(b => new { b.LocationId, b.ProductId }).IsUnique();
    }
}
