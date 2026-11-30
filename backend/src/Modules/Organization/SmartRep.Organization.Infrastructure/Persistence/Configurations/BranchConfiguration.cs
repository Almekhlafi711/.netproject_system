using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Organization.Domain;
using SmartRep.Organization.Domain.Branches;
using SmartRep.Organization.Domain.Companies;

namespace SmartRep.Organization.Infrastructure.Persistence.Configurations;

internal sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> builder)
    {
        builder.ToTable("Branches");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Code).HasMaxLength(CodeFormat.MaxLength).IsRequired();
        builder.Property(b => b.Name).HasMaxLength(150).IsRequired();
        builder.Property(b => b.City).HasMaxLength(100);
        builder.Property(b => b.Address).HasMaxLength(300);
        builder.Property(b => b.Phone).HasMaxLength(30);
        builder.Property(b => b.CostCenterCode).HasMaxLength(Branch.CostCenterMaxLength);

        // رمز الفرع يدخل في الترقيم الرسمي للمستندات: حروف لاتينية وأرقام وشرطة فقط (يتحقق منه تطبيق المزامنة أولاً)
        builder.HasCheck("Code", "LEN([Code]) > 0 AND [Code] NOT LIKE N'%[^A-Za-z0-9-]%'");

        // علاقة داخل نفس الوحدة: مفتاح أجنبي حقيقي في القاعدة يضمن سلامة البيانات.
        // Restrict: لا يُحذف شيء بالتتابع، لأن الحذف عندنا منطقي أصلاً
        builder.HasOne<Company>().WithMany().HasForeignKey(b => b.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(b => new { b.CompanyId, b.Code }).IsUnique().HasFilter("[IsDeleted] = 0");
    }
}
