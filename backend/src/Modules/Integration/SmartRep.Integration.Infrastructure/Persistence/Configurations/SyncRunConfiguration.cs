using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Integration.Domain.Sync;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.Integration.Infrastructure.Persistence.Configurations;

internal sealed class SyncRunConfiguration : IEntityTypeConfiguration<SyncRun>
{
    public void Configure(EntityTypeBuilder<SyncRun> builder)
    {
        builder.ToTable("SyncRuns");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Feed).HasMaxLength(SyncState.FeedMaxLength).IsUnicode(false).IsRequired();
        builder.Property(r => r.SourceSystem).HasMaxLength(SourceSystems.MaxLength).IsUnicode(false).IsRequired();
        builder.Property(r => r.TriggeredBy).HasMaxLength(SyncRun.TriggerMaxLength).IsRequired();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Error).HasMaxLength(SyncState.ErrorMaxLength);
        builder.HasCheck("Counts", "[Pages] >= 0 AND [Fetched] >= 0 AND [Created] >= 0 AND [Updated] >= 0 AND [Deactivated] >= 0 AND [Unchanged] >= 0 AND [Failed] >= 0");

        // السجل يُقرأ دائماً للشركة الأحدث أولاً، ولمسار واحد أحياناً
        builder.HasIndex(r => new { r.CompanyId, r.StartedAtUtc });
        builder.HasIndex(r => new { r.CompanyId, r.Feed, r.StartedAtUtc });
    }
}
