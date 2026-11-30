using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Identity.Domain.Salespersons;
using SmartRep.Identity.Domain.Users;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Identity.Infrastructure.Persistence.Configurations;

internal sealed class SalespersonConfiguration : IEntityTypeConfiguration<Salesperson>
{
    public void Configure(EntityTypeBuilder<Salesperson> builder)
    {
        builder.ToTable("Salespersons");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Code).HasMaxLength(Salesperson.CodeMaxLength).IsRequired();
        builder.Property(s => s.Name).HasMaxLength(Salesperson.NameMaxLength).IsRequired();
        builder.Property(s => s.Phone).HasMaxLength(Salesperson.PhoneMaxLength);

        // رمز المندوب فريد في الشركة: هو ما تُنسب إليه الفواتير في الـ ERP
        builder.HasIndex(s => new { s.CompanyId, s.Code }).IsUnique();

        // D1: حساب واحد لكل مندوب، ومندوب واحد لكل حساب
        builder.HasIndex(s => s.UserId).IsUnique().HasFilter("[UserId] IS NOT NULL");
        builder.HasOne<AppUser>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(s => new { s.CompanyId, s.BranchId });
        builder.HasCheck("Code", "LEN([Code]) > 0");
    }
}
