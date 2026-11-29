using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.Governance.Domain.Archive;
using SmartRep.Governance.Domain.Policies;
using SmartRep.Governance.Domain.Records;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Governance.Infrastructure.Persistence;

/// <summary>
/// قاعدة بيانات وحدة الحوكمة (schema: gov). هي المالكة لجدول سجل التدقيق المشترك،
/// ولجدول عدادات الترقيم الرسمي، ولجدول مفاتيح عدم التكرار.
/// </summary>
public sealed class GovernanceDbContext(DbContextOptions<GovernanceDbContext> options, ICurrentUser currentUser)
    : ModuleDbContext(options, currentUser), IGovernanceDbContext
{
    public const string SchemaName = "gov";

    public override string Schema => SchemaName;

    protected override bool OwnsAuditLog => true;

    public DbSet<SystemPolicy> SystemPolicies => Set<SystemPolicy>();

    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();

    public DbSet<IdempotentRequest> IdempotentRequests => Set<IdempotentRequest>();

    public DbSet<ArchiveRecord> ArchiveRecords => Set<ArchiveRecord>();

    public DbSet<ArchiveEditRequest> ArchiveEditRequests => Set<ArchiveEditRequest>();

    public DbSet<ArchiveVersion> ArchiveVersions => Set<ArchiveVersion>();

    public DbSet<ArchiveAttachment> ArchiveAttachments => Set<ArchiveAttachment>();

    public DbSet<ApprovalRequest> ApprovalRequests => Set<ApprovalRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // نطاق الأرشيف: نفس الشركة، ومن نطاقه فرع يرى مستندات فرعه ومستندات الشركة العامة
        modelBuilder.Entity<ArchiveRecord>().HasQueryFilter(
            QueryFilters.DataScope,
            r => r.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || CurrentScopeLevel == ScopeLevel.None
                     || r.BranchId == null
                     || r.BranchId == ScopeBranchId));
    }
}

internal sealed class ArchiveRecordConfiguration : IEntityTypeConfiguration<ArchiveRecord>
{
    public void Configure(EntityTypeBuilder<ArchiveRecord> builder)
    {
        builder.ToTable("ArchiveRecords");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Title).HasMaxLength(200).IsRequired();
        builder.Property(r => r.ReferenceNumber).HasMaxLength(60).IsRequired();
        builder.Property(r => r.Description).HasMaxLength(1000);
        builder.Property(r => r.LastReason).HasMaxLength(1500);
        builder.Property(r => r.DocumentType).HasConversion<string>().HasMaxLength(30);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Ignore(r => r.IsLocked);
        builder.HasIndex(r => new { r.CompanyId, r.BranchId, r.Status });
        builder.HasIndex(r => r.ReferenceNumber);

        builder.HasMany(r => r.Versions).WithOne().HasForeignKey(v => v.RecordId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(r => r.Versions).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(r => r.Attachments).WithOne().HasForeignKey(a => a.RecordId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(r => r.Attachments).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ArchiveVersionConfiguration : IEntityTypeConfiguration<ArchiveVersion>
{
    public void Configure(EntityTypeBuilder<ArchiveVersion> builder)
    {
        // الجدول يُنشأ في الـ Migration كجدول Ledger للإضافة فقط (لا تعديل ولا حذف للنسخ أبداً)
        builder.ToTable("ArchiveVersions");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Title).HasMaxLength(200).IsRequired();
        builder.Property(v => v.Reason).HasMaxLength(1500).IsRequired();
        builder.Property(v => v.ByName).HasMaxLength(150).IsRequired();
        builder.Property(v => v.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(v => new { v.RecordId, v.Version }).IsUnique();
    }
}

internal sealed class ArchiveAttachmentConfiguration : IEntityTypeConfiguration<ArchiveAttachment>
{
    public void Configure(EntityTypeBuilder<ArchiveAttachment> builder)
    {
        builder.ToTable("ArchiveAttachments");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.FileName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(a => a.StorageKey).HasMaxLength(300).IsRequired();
        builder.Property(a => a.Sha256).HasMaxLength(64).IsRequired();
        builder.Property(a => a.UploadedByName).HasMaxLength(150).IsRequired();
    }
}

internal sealed class ArchiveEditRequestConfiguration : IEntityTypeConfiguration<ArchiveEditRequest>
{
    public void Configure(EntityTypeBuilder<ArchiveEditRequest> builder)
    {
        builder.ToTable("ArchiveEditRequests");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.RecordTitle).HasMaxLength(200).IsRequired();
        builder.Property(e => e.RequestedByName).HasMaxLength(150).IsRequired();
        builder.Property(e => e.Reason).HasMaxLength(500).IsRequired();
        builder.Property(e => e.ProposedChange).HasMaxLength(1000).IsRequired();
        builder.Property(e => e.ProposedTitle).HasMaxLength(200);
        builder.Property(e => e.ReviewedByName).HasMaxLength(150);
        builder.Property(e => e.ReviewNote).HasMaxLength(500);
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasOne<ArchiveRecord>().WithMany().HasForeignKey(e => e.RecordId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.RecordId, e.Status });
    }
}

internal sealed class SystemPolicyConfiguration : IEntityTypeConfiguration<SystemPolicy>
{
    public void Configure(EntityTypeBuilder<SystemPolicy> builder)
    {
        builder.ToTable("SystemPolicies");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Key).HasMaxLength(100).IsRequired();
        builder.Property(p => p.Value).HasMaxLength(1000).IsRequired();
        builder.Property(p => p.ValueType).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Category).HasMaxLength(50).IsRequired();
        builder.Property(p => p.Description).HasMaxLength(500).IsRequired();
        builder.HasIndex(p => p.Key).IsUnique();
    }
}

internal sealed class DocumentSequenceConfiguration : IEntityTypeConfiguration<DocumentSequence>
{
    public void Configure(EntityTypeBuilder<DocumentSequence> builder)
    {
        builder.ToTable("DocumentSequences");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("LastNumber", "[LastNumber] >= 0");

        // مفتاح مركب: عداد مستقل لكل نوع مستند وفرع وسنة
        builder.HasKey(s => new { s.DocumentType, s.BranchCode, s.Year });
        builder.Property(s => s.DocumentType).HasMaxLength(10);
        builder.Property(s => s.BranchCode).HasMaxLength(20);
    }
}

internal sealed class IdempotentRequestConfiguration : IEntityTypeConfiguration<IdempotentRequest>
{
    public void Configure(EntityTypeBuilder<IdempotentRequest> builder)
    {
        builder.ToTable("IdempotentRequests");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Key).HasMaxLength(100).IsRequired();
        builder.Property(r => r.RequestPath).HasMaxLength(300).IsRequired();

        // الفهرس الفريد هو الضمانة الحقيقية: حتى لو وصل طلبان متطابقان في نفس اللحظة لن يُحفظ إلا واحد
        builder.HasIndex(r => new { r.UserId, r.Key }).IsUnique();
        builder.HasIndex(r => r.ExpiresAtUtc);
    }
}

internal sealed class ApprovalRequestConfiguration : IEntityTypeConfiguration<ApprovalRequest>
{
    public void Configure(EntityTypeBuilder<ApprovalRequest> builder)
    {
        builder.ToTable("ApprovalRequests");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Levels", "[CurrentLevel] BETWEEN 1 AND 3 AND [RequiredLevel] BETWEEN 1 AND 3");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Type).HasMaxLength(30).IsRequired();
        builder.Property(r => r.Title).HasMaxLength(200).IsRequired();
        builder.Property(r => r.Reference).HasMaxLength(60);
        builder.Property(r => r.Reason).HasMaxLength(500).IsRequired();
        builder.Property(r => r.RequestedByName).HasMaxLength(200).IsRequired();
        builder.Property(r => r.DecidedByName).HasMaxLength(200);
        builder.Property(r => r.DecisionNote).HasMaxLength(500);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);

        // صندوق القرار والتصعيد يقرآن المعلّق حسب المهلة؛ والمستند يبحث عن طلبه المفتوح
        builder.HasIndex(r => new { r.CompanyId, r.Status, r.DueAtUtc });
        builder.HasIndex(r => new { r.Type, r.SourceId });
        builder.HasMany(r => r.Steps).WithOne().HasForeignKey(s => s.RequestId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Steps).HasField("_steps").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ApprovalStepConfiguration : IEntityTypeConfiguration<ApprovalStep>
{
    public void Configure(EntityTypeBuilder<ApprovalStep> builder)
    {
        builder.ToTable("ApprovalSteps");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.ActorName).HasMaxLength(200).IsRequired();
        builder.Property(s => s.Note).HasMaxLength(500);
        builder.Property(s => s.Action).HasConversion<string>().HasMaxLength(20);
    }
}
