using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Integration.Domain.Sync;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.Integration.Infrastructure.Persistence.Configurations;

internal sealed class SyncStateConfiguration : IEntityTypeConfiguration<SyncState>
{
    public void Configure(EntityTypeBuilder<SyncState> builder)
    {
        builder.ToTable("SyncStates");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Feed).HasMaxLength(SyncState.FeedMaxLength).IsUnicode(false).IsRequired();
        builder.Property(s => s.SourceSystem).HasMaxLength(SourceSystems.MaxLength).IsUnicode(false).IsRequired();
        builder.Property(s => s.LastStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.LastError).HasMaxLength(SyncState.ErrorMaxLength);
        builder.HasCheck("Failures", "[ConsecutiveFailures] >= 0");

        // حالة واحدة لكل مسار في كل شركة
        builder.HasIndex(s => new { s.CompanyId, s.Feed }).IsUnique();
    }
}
