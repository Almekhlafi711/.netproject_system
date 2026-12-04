using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Governance.Domain.Approvals;

namespace SmartRep.Governance.Infrastructure.Persistence.Configurations;

internal sealed class ApprovalStepConfiguration : IEntityTypeConfiguration<ApprovalStep>
{
    public void Configure(EntityTypeBuilder<ApprovalStep> builder)
    {
        builder.ToTable("ApprovalSteps");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.ActorName).HasMaxLength(200).IsRequired();
        builder.Property(s => s.Note).HasMaxLength(ApprovalRequest.MaxNoteLength);
        builder.Property(s => s.Action).HasConversion<string>().HasMaxLength(20);
    }
}
