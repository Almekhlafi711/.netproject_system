using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Integration.Domain.Sync;
using SmartRep.SharedKernel.Domain;

namespace SmartRep.Integration.Infrastructure.Persistence.Configurations;

internal sealed class SyncRecordErrorConfiguration : IEntityTypeConfiguration<SyncRecordError>
{
    public void Configure(EntityTypeBuilder<SyncRecordError> builder)
    {
        builder.ToTable("SyncRecordErrors");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Feed).HasMaxLength(SyncState.FeedMaxLength).IsUnicode(false).IsRequired();
        builder.Property(e => e.ExternalId).HasMaxLength(ExternalOwnership.ExternalIdMaxLength).IsUnicode(false).IsRequired();
        builder.Property(e => e.Reason).HasMaxLength(SyncRecordError.ReasonMaxLength).IsRequired();

        // أخطاء تشغيل بعينه، وأحدث أخطاء الشركة أو المسار
        builder.HasIndex(e => e.RunId);
        builder.HasIndex(e => new { e.CompanyId, e.Feed, e.OccurredAtUtc });
    }
}
