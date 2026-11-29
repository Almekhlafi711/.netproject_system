using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Integration.Domain.Outbound;

namespace SmartRep.Integration.Infrastructure.Persistence.Configurations;

internal sealed class OutboundDocumentConfiguration : IEntityTypeConfiguration<OutboundDocument>
{
    public void Configure(EntityTypeBuilder<OutboundDocument> builder)
    {
        builder.ToTable("OutboundDocuments");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.TargetSystem).HasMaxLength(OutboundDocument.TargetSystemMaxLength).IsUnicode(false).IsRequired();
        builder.Property(d => d.Path).HasMaxLength(OutboundDocument.PathMaxLength).IsUnicode(false).IsRequired();
        builder.Property(d => d.DocumentType).HasMaxLength(OutboundDocument.DocumentTypeMaxLength).IsUnicode(false).IsRequired();
        builder.Property(d => d.DocumentNumber).HasMaxLength(OutboundDocument.DocumentNumberMaxLength).IsRequired();
        builder.Property(d => d.PayloadJson).IsRequired();
        builder.Property(d => d.PayloadSha256).HasMaxLength(64).IsUnicode(false).IsFixedLength().IsRequired();
        builder.Property(d => d.Status).HasConversion<string>().HasMaxLength(12);
        builder.Property(d => d.ExternalReference).HasMaxLength(OutboundDocument.ReferenceMaxLength);
        builder.Property(d => d.LastError).HasMaxLength(OutboundDocument.ErrorMaxLength);
        builder.HasCheck("Attempts", $"[Attempts] >= 0 AND [Attempts] <= {OutboundDocument.MaxAttempts}");

        // المستند نفسه لا يدخل الطابور مرتين مهما تكرر حدثه (مع فحص الطابور قبل الإضافة)
        builder.HasIndex(d => new { d.TargetSystem, d.DocumentType, d.DocumentId }).IsUnique();

        // المرسِل يقرأ ما حان موعده فقط: فهرس مرشَّح صغير على المنتظر
        builder.HasIndex(d => d.NextAttemptAtUtc).HasFilter("[Status] = N'Pending'").HasDatabaseName("IX_OutboundDocuments_Due");
        builder.HasIndex(d => new { d.CompanyId, d.Status, d.CreatedAtUtc });
    }
}
