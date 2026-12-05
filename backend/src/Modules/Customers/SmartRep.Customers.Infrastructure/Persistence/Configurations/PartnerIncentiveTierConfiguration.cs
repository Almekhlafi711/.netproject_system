using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Customers.Domain.Partners;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Customers.Infrastructure.Persistence.Configurations;

internal sealed class PartnerIncentiveTierConfiguration : IEntityTypeConfiguration<PartnerIncentiveTier>
{
    public void Configure(EntityTypeBuilder<PartnerIncentiveTier> builder)
    {
        builder.ToTable("PartnerIncentiveTiers");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Tier", "[MinQuantity] > 0 AND [BonusPercent] > 0 AND [BonusPercent] <= 100");
        builder.HasKey(t => t.Id);
    }
}
