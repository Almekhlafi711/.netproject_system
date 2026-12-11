using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Governance.Domain.Approvals;

namespace SmartRep.Governance.Infrastructure.Persistence.Configurations;

internal sealed class ApprovalPartyConfiguration : IEntityTypeConfiguration<ApprovalParty>
{
    public void Configure(EntityTypeBuilder<ApprovalParty> builder)
    {
        builder.ToTable("ApprovalRequestParties");
        builder.HasKey(p => new { p.RequestId, p.UserId });
        builder.HasIndex(p => p.UserId);
    }
}
