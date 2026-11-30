using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Identity.Domain.Users;

namespace SmartRep.Identity.Infrastructure.Persistence.Configurations;

internal sealed class TeamMembershipChangeConfiguration : IEntityTypeConfiguration<TeamMembershipChange>
{
    public void Configure(EntityTypeBuilder<TeamMembershipChange> builder)
    {
        builder.ToTable("TeamChanges");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.UserName).HasMaxLength(150).IsRequired();
        builder.Property(c => c.Kind).HasMaxLength(20).IsRequired();
        builder.Property(c => c.ChangedByName).HasMaxLength(150).IsRequired();
        builder.Property(c => c.Reason).HasMaxLength(300);
        builder.HasIndex(c => new { c.BranchId, c.AtUtc });
        builder.HasIndex(c => c.UserId);
    }
}
