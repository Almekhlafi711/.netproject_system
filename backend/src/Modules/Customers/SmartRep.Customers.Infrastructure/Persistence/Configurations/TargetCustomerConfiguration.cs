using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Customers.Domain.Prospects;

namespace SmartRep.Customers.Infrastructure.Persistence.Configurations;

internal sealed class TargetCustomerConfiguration : IEntityTypeConfiguration<TargetCustomer>
{
    public void Configure(EntityTypeBuilder<TargetCustomer> builder)
    {
        builder.ToTable("TargetCustomers");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Name).HasMaxLength(200).IsRequired();
        builder.Property(p => p.Segment).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.ContactPerson).HasMaxLength(120);
        builder.Property(p => p.Phone).HasMaxLength(30);
        builder.Property(p => p.City).HasMaxLength(80);
        builder.Property(p => p.Address).HasMaxLength(300);
        builder.Property(p => p.Notes).HasMaxLength(1000);
        builder.Property(p => p.SubmittedByName).HasMaxLength(200).IsRequired();
        builder.Property(p => p.ReviewedByName).HasMaxLength(200);
        builder.Property(p => p.ReviewNote).HasMaxLength(500);
        builder.Property(p => p.Latitude).HasPrecision(9, 6);
        builder.Property(p => p.Longitude).HasPrecision(9, 6);
        builder.HasIndex(p => new { p.CompanyId, p.BranchId, p.Status });
        builder.HasIndex(p => p.SubmittedById);
    }
}
