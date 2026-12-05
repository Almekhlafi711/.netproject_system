using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Customers.Domain.Customers;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Customers.Infrastructure.Persistence.Configurations;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("CreditLimit", "[CreditLimit] >= 0");
        builder.HasCheck("PaymentTermDays", "[PaymentTermDays] >= 0");
        builder.HasCheck("GeofenceMeters", "[GeofenceMeters] > 0");
        builder.HasCheck("Coordinates", "([Latitude] IS NULL OR [Latitude] BETWEEN -90 AND 90) AND ([Longitude] IS NULL OR [Longitude] BETWEEN -180 AND 180)");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Code).HasMaxLength(20).IsRequired();
        builder.Property(c => c.Name).HasMaxLength(200).IsRequired();
        builder.Property(c => c.LegalName).HasMaxLength(200);
        builder.Property(c => c.Segment).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Origin).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.StatusReason).HasMaxLength(300);
        builder.Property(c => c.CreditHoldReason).HasMaxLength(300);
        builder.Property(c => c.ContactPerson).HasMaxLength(120);
        builder.Property(c => c.Phone).HasMaxLength(30);
        builder.Property(c => c.City).HasMaxLength(80);
        builder.Property(c => c.Address).HasMaxLength(300);
        builder.Property(c => c.TaxNumber).HasMaxLength(50);
        builder.Property(c => c.CommercialRegister).HasMaxLength(50);
        builder.Property(c => c.Notes).HasMaxLength(1000);
        builder.Property(c => c.CurrentRepName).HasMaxLength(200);

        // الإحداثيات بدقة ستة أرقام عشرية (≈ 10 سم)، تكفي للتحقق الجغرافي من الزيارة
        builder.Property(c => c.Latitude).HasPrecision(9, 6);
        builder.Property(c => c.Longitude).HasPrecision(9, 6);

        builder.HasIndex(c => new { c.CompanyId, c.Code }).IsUnique();
        builder.HasIndex(c => new { c.CompanyId, c.BranchId, c.Status });
        builder.HasIndex(c => c.CurrentRepId);
        builder.HasIndex(c => c.CurrentTeamId);

        builder.HasMany(c => c.Assignments).WithOne().HasForeignKey(a => a.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(c => c.Assignments).HasField("_assignments").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
