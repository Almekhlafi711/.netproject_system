using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Identity.Domain.Access;
using SmartRep.Identity.Domain.Users;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Identity.Infrastructure.Persistence.Configurations;

internal sealed class PermissionGrantConfiguration : IEntityTypeConfiguration<PermissionGrant>
{
    public void Configure(EntityTypeBuilder<PermissionGrant> builder)
    {
        builder.ToTable("PermissionGrants");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Permission).HasMaxLength(PermissionGrant.PermissionMaxLength).IsUnicode(false).IsRequired();
        builder.Property(g => g.Reason).HasMaxLength(PermissionGrant.ReasonMaxLength).IsRequired();
        builder.Property(g => g.GrantedByName).HasMaxLength(PermissionGrant.NameMaxLength).IsRequired();
        builder.Property(g => g.RevokedByName).HasMaxLength(PermissionGrant.NameMaxLength);
        builder.Property(g => g.RevokeReason).HasMaxLength(PermissionGrant.ReasonMaxLength);
        builder.Property(g => g.Status).HasConversion<string>().HasMaxLength(10);

        // المستخدمون لا يُحذفون (يُوقفون)، فالمنح يبقى أثراً دائماً على الممنوح والمانح والساحب
        builder.HasOne<AppUser>().WithMany().HasForeignKey(g => g.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(g => g.GrantedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(g => g.RevokedById).OnDelete(DeleteBehavior.Restrict);

        // منح سارٍ واحد لكل موظف وصلاحية مهما تزامن مانحان؛ والفهرس نفسه يخدم حساب الصلاحيات عند كل إصدار توكن
        builder.HasIndex(g => new { g.UserId, g.Permission })
            .IsUnique()
            .HasFilter("[Status] = N'Active'")
            .IncludeProperties(g => g.ExpiresAtUtc)
            .HasDatabaseName("UX_PermissionGrants_Active");

        // المهمة الدورية تقرأ السارية ذات المدة فقط
        builder.HasIndex(g => g.ExpiresAtUtc)
            .HasFilter("[Status] = N'Active' AND [ExpiresAtUtc] IS NOT NULL")
            .HasDatabaseName("IX_PermissionGrants_Expiring");
        builder.HasIndex(g => new { g.CompanyId, g.GrantedAtUtc });

        builder.HasCheck("Reason", $"LEN([Reason]) >= {PermissionGrant.ReasonMinLength}");
        builder.HasCheck("Expiry", "[ExpiresAtUtc] IS NULL OR [ExpiresAtUtc] > [GrantedAtUtc]");
        builder.HasCheck("Ended", "([Status] = N'Active' AND [EndedAtUtc] IS NULL) OR ([Status] <> N'Active' AND [EndedAtUtc] IS NOT NULL)");
        builder.HasCheck(
            "Revocation",
            "([Status] = N'Revoked' AND [RevokedById] IS NOT NULL AND [RevokedByName] IS NOT NULL AND [RevokeReason] IS NOT NULL) " +
            "OR ([Status] <> N'Revoked' AND [RevokedById] IS NULL AND [RevokedByName] IS NULL AND [RevokeReason] IS NULL)");
    }
}
