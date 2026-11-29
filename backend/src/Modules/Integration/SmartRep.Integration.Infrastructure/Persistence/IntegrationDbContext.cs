using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.Integration.Domain;
using SmartRep.Integration.Domain.Outbound;
using SmartRep.Integration.Domain.Sync;

namespace SmartRep.Integration.Infrastructure.Persistence;

/// <summary>
/// قاعدة بيانات وحدة Integration (schema: erp): مزامنة البيانات الواردة من أنظمة الشركة وسجلها، وطابور المستندات
/// الصادرة إليها (ADR-0004)، وعملاء الـ API الخارجيون، ودفعات التصدير الليلي السابقة.
/// </summary>
public sealed class IntegrationDbContext(DbContextOptions<IntegrationDbContext> options, ICurrentUser currentUser)
    : ModuleDbContext(options, currentUser), IIntegrationDbContext
{
    public const string SchemaName = "erp";

    public override string Schema => SchemaName;

    public DbSet<ErpExportBatch> Batches => Set<ErpExportBatch>();

    public DbSet<ApiClient> ApiClients => Set<ApiClient>();

    public DbSet<SyncState> SyncStates => Set<SyncState>();

    public DbSet<SyncRun> SyncRuns => Set<SyncRun>();

    public DbSet<SyncRecordError> SyncRecordErrors => Set<SyncRecordError>();

    public DbSet<OutboundDocument> OutboundDocuments => Set<OutboundDocument>();
}

internal sealed class ErpExportBatchConfiguration : IEntityTypeConfiguration<ErpExportBatch>
{
    public void Configure(EntityTypeBuilder<ErpExportBatch> builder)
    {
        builder.ToTable("ExportBatches");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.BranchCode).HasMaxLength(20).IsRequired();
        // رمز تزامن: تأكيدان متزامنان للدفعة نفسها لا يُرحّلانها مرتين (BR-21)
        builder.Property(b => b.Status).HasConversion<string>().HasMaxLength(12).IsConcurrencyToken();
        builder.Property(b => b.InvoicesTotal).HasPrecision(18, 2);
        builder.Property(b => b.ReceiptsTotal).HasPrecision(18, 2);
        builder.Property(b => b.ReturnsTotal).HasPrecision(18, 2);
        builder.Property(b => b.ErpReference).HasMaxLength(60);
        builder.Property(b => b.Error).HasMaxLength(500);
        builder.Property(b => b.RequestedByName).HasMaxLength(200).IsRequired();
        builder.Property(b => b.AcknowledgedBy).HasMaxLength(ApiClient.NameMaxLength);

        // BR-21: دفعة واحدة لكل فرع ويوم — قيد فريد يمنع التكرار حتى مع تزامن التصدير الليلي واليدوي
        builder.HasIndex(b => new { b.CompanyId, b.BranchId, b.BusinessDate }).IsUnique();
    }
}

internal sealed class ApiClientConfiguration : IEntityTypeConfiguration<ApiClient>
{
    public void Configure(EntityTypeBuilder<ApiClient> builder)
    {
        builder.ToTable("ApiClients");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Name).HasMaxLength(ApiClient.NameMaxLength).IsRequired();
        builder.Property(c => c.Notes).HasMaxLength(ApiClient.NotesMaxLength);
        builder.Property(c => c.KeyPrefix).HasMaxLength(8).IsUnicode(false).IsRequired();
        builder.Property(c => c.SecretHash).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(c => c.Scopes).HasMaxLength(200).IsUnicode(false).IsRequired();
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(10);
        builder.Property(c => c.CreatedByName).HasMaxLength(200).IsRequired();
        builder.Property(c => c.LastUsedIp).HasMaxLength(45).IsUnicode(false);
        builder.Property(c => c.RevokedByName).HasMaxLength(200);
        builder.Property(c => c.RevokeReason).HasMaxLength(ApiClient.NotesMaxLength);
        builder.Ignore(c => c.ScopeList);

        // المصادقة تبحث بالمقدمة ثم تقارن البصمة؛ المقدمة فريدة عبر كل الشركات
        builder.HasIndex(c => c.KeyPrefix).IsUnique();
        builder.HasIndex(c => new { c.CompanyId, c.Status });
    }
}
