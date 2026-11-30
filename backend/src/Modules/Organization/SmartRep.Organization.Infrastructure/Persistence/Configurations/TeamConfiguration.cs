using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Organization.Domain;
using SmartRep.Organization.Domain.Branches;
using SmartRep.Organization.Domain.Companies;
using SmartRep.Organization.Domain.Teams;
using SmartRep.Organization.Domain.Territories;

namespace SmartRep.Organization.Infrastructure.Persistence.Configurations;

internal sealed class TeamConfiguration : IEntityTypeConfiguration<Team>
{
    public void Configure(EntityTypeBuilder<Team> builder)
    {
        builder.ToTable("Teams");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Code).HasMaxLength(CodeFormat.MaxLength).IsRequired();
        builder.Property(t => t.Name).HasMaxLength(150).IsRequired();
        builder.HasCheck("Code", "LEN([Code]) > 0");

        builder.HasOne<Company>().WithMany().HasForeignKey(t => t.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(t => t.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Territory>().WithMany().HasForeignKey(t => t.TerritoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(t => new { t.BranchId, t.Code }).IsUnique().HasFilter("[IsDeleted] = 0");

        // فهرس على المشرف لأن وحدة الهوية تسأل كثيراً: «ما فرق هذا المشرف؟»
        builder.HasIndex(t => t.SupervisorUserId);
    }
}
