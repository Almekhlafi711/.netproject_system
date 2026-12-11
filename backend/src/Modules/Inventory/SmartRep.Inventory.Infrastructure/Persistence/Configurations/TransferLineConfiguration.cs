using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;

namespace SmartRep.Inventory.Infrastructure.Persistence.Configurations;

internal sealed class TransferLineConfiguration : IEntityTypeConfiguration<TransferLine>
{
    public void Configure(EntityTypeBuilder<TransferLine> builder)
    {
        builder.ToTable("TransferLines");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Quantities", "[Dispatched] >= 0 AND ([Received] IS NULL OR [Received] >= 0)");

        // F5.5: ما دخل الوجهة لا يتجاوز المصروف ولا المبلَّغ (الزيادة لا تدخل إلا بتسوية معتمدة)
        builder.HasCheck("Entered", "[Entered] >= 0 AND [Entered] <= [Dispatched] AND ([Received] IS NULL OR [Entered] <= [Received])");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.ProductCode).HasMaxLength(30).IsRequired();
        builder.Property(l => l.ProductName).HasMaxLength(200).IsRequired();
        builder.Ignore(l => l.Product);
    }
}
