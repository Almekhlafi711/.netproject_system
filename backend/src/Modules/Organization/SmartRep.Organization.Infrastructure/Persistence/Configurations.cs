using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Organization.Domain;
using SmartRep.Organization.Domain.Branches;
using SmartRep.Organization.Domain.Companies;
using SmartRep.Organization.Domain.Teams;
using SmartRep.Organization.Domain.Territories;

namespace SmartRep.Organization.Infrastructure.Persistence;

// إعدادات الجداول (Fluent API). نضعها هنا لا داخل الكيانات حتى تبقى طبقة النطاق نظيفة من تفاصيل التخزين.

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> builder)
    {
        builder.ToTable("Companies");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Code).HasMaxLength(CodeFormat.MaxLength).IsRequired();
        builder.Property(c => c.Name).HasMaxLength(200).IsRequired();
        builder.Property(c => c.TaxNumber).HasMaxLength(50);

        // فهرس فريد مُرشَّح: الرمز فريد بين السجلات غير المحذوفة فقط
        builder.HasIndex(c => c.Code).IsUnique().HasFilter("[IsDeleted] = 0");
    }
}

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

        // علاقة داخل نفس الوحدة: مفتاح أجنبي حقيقي في القاعدة يضمن سلامة البيانات.
        // Restrict: لا يُحذف شيء بالتتابع، لأن الحذف عندنا منطقي أصلاً
        builder.HasOne<Company>().WithMany().HasForeignKey(b => b.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(b => new { b.CompanyId, b.Code }).IsUnique().HasFilter("[IsDeleted] = 0");
    }
}

internal sealed class TerritoryConfiguration : IEntityTypeConfiguration<Territory>
{
    public void Configure(EntityTypeBuilder<Territory> builder)
    {
        builder.ToTable("Territories");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Code).HasMaxLength(CodeFormat.MaxLength).IsRequired();
        builder.Property(t => t.Name).HasMaxLength(150).IsRequired();
        builder.Property(t => t.Description).HasMaxLength(500);

        builder.HasOne<Company>().WithMany().HasForeignKey(t => t.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(t => t.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(t => new { t.BranchId, t.Code }).IsUnique().HasFilter("[IsDeleted] = 0");
    }
}

internal sealed class TeamConfiguration : IEntityTypeConfiguration<Team>
{
    public void Configure(EntityTypeBuilder<Team> builder)
    {
        builder.ToTable("Teams");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Code).HasMaxLength(CodeFormat.MaxLength).IsRequired();
        builder.Property(t => t.Name).HasMaxLength(150).IsRequired();

        builder.HasOne<Company>().WithMany().HasForeignKey(t => t.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(t => t.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Territory>().WithMany().HasForeignKey(t => t.TerritoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(t => new { t.BranchId, t.Code }).IsUnique().HasFilter("[IsDeleted] = 0");

        // فهرس على المشرف لأن وحدة الهوية تسأل كثيراً: «ما فرق هذا المشرف؟»
        builder.HasIndex(t => t.SupervisorUserId);
    }
}
