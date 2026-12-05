using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Customers.Domain.Customers;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Customers.Infrastructure.Persistence.Configurations;

internal sealed class CustomerAssignmentConfiguration : IEntityTypeConfiguration<CustomerAssignment>
{
    public void Configure(EntityTypeBuilder<CustomerAssignment> builder)
    {
        builder.ToTable("CustomerAssignments");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Period", "[ValidTo] IS NULL OR [ValidTo] >= [ValidFrom]");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.RepName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.PreviousRepName).HasMaxLength(200);
        builder.Property(a => a.AssignedByName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.Reason).HasMaxLength(300);
        builder.Property(a => a.DebtResponsibility).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(a => new { a.CustomerId, a.ValidFrom });
        builder.HasIndex(a => new { a.RepId, a.ValidTo });

        // BR-04 في القاعدة نفسها: إسناد «حالي» واحد فقط لكل عميل
        builder.HasIndex(a => a.CustomerId).IsUnique().HasFilter("[ValidTo] IS NULL").HasDatabaseName("UX_CustomerAssignments_Current");
    }
}
