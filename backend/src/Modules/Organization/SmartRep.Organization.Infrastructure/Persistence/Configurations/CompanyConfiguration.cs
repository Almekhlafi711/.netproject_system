using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Organization.Domain;
using SmartRep.Organization.Domain.Companies;

namespace SmartRep.Organization.Infrastructure.Persistence.Configurations;

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> builder)
    {
        builder.ToTable("Companies");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Code).HasMaxLength(CodeFormat.MaxLength).IsRequired();
        builder.Property(c => c.Name).HasMaxLength(200).IsRequired();
        builder.Property(c => c.TaxNumber).HasMaxLength(50);
        builder.HasCheck("Code", "LEN([Code]) > 0");

        // فهرس فريد مُرشَّح: الرمز فريد بين السجلات غير المحذوفة فقط
        builder.HasIndex(c => c.Code).IsUnique().HasFilter("[IsDeleted] = 0");
    }
}
