using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Domain.Alerts;
using SmartRep.Field.Domain.Finance;
using SmartRep.Field.Domain.Trips;
using SmartRep.Field.Domain.Visits;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Field.Infrastructure.Persistence;

/// <summary>
/// قاعدة بيانات وحدة الميدان (schema: field). نطاق البيانات: الشركة، أو الفرع، أو الفريق، أو المندوب لرحلاته.
/// جدول نقاط التتبع أكبر جداول النظام: إضافة فقط، مع فهرس على (الرحلة، الوقت) للمسار.
/// </summary>
public sealed class FieldDbContext(DbContextOptions<FieldDbContext> options, ICurrentUser currentUser)
    : ModuleDbContext(options, currentUser), IFieldDbContext
{
    public const string SchemaName = "field";

    public override string Schema => SchemaName;

    public DbSet<Trip> Trips => Set<Trip>();

    public DbSet<GpsPoint> GpsPoints => Set<GpsPoint>();

    public DbSet<Visit> Visits => Set<Visit>();

    public DbSet<FieldAlert> Alerts => Set<FieldAlert>();

    public DbSet<Expense> Expenses => Set<Expense>();

    public DbSet<DailyClosing> Closings => Set<DailyClosing>();

    public DbSet<Custody> Custodies => Set<Custody>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Trip>().HasQueryFilter(
            QueryFilters.DataScope,
            t => t.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || (CurrentScopeLevel == ScopeLevel.Branch && t.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && t.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && t.RepId == ScopeUserId)));

        modelBuilder.Entity<GpsPoint>().HasQueryFilter(
            QueryFilters.DataScope,
            p => p.CompanyId == ScopeCompanyId && (CurrentScopeLevel != ScopeLevel.Own || p.RepId == ScopeUserId) && CurrentScopeLevel != ScopeLevel.None);

        modelBuilder.Entity<Visit>().HasQueryFilter(
            QueryFilters.DataScope,
            v => v.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || (CurrentScopeLevel == ScopeLevel.Branch && v.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && v.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && v.RepId == ScopeUserId)));

        modelBuilder.Entity<Expense>().HasQueryFilter(
            QueryFilters.DataScope,
            e => e.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || (CurrentScopeLevel == ScopeLevel.Branch && e.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && e.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && e.RepId == ScopeUserId)));

        modelBuilder.Entity<DailyClosing>().HasQueryFilter(
            QueryFilters.DataScope,
            c => c.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || (CurrentScopeLevel == ScopeLevel.Branch && c.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && c.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && c.RepId == ScopeUserId)));

        // العهد: أمين المستودع (نطاق المستودع) يسلّم ويسوّي عهد فرعه
        modelBuilder.Entity<Custody>().HasQueryFilter(
            QueryFilters.DataScope,
            c => c.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && c.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && c.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && (c.HolderId == ScopeUserId || c.RequestedById == ScopeUserId))));

        modelBuilder.Entity<FieldAlert>().HasQueryFilter(
            QueryFilters.DataScope,
            a => a.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || (CurrentScopeLevel == ScopeLevel.Branch && a.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && a.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && a.RepId == ScopeUserId)));
    }
}

internal sealed class TripConfiguration : IEntityTypeConfiguration<Trip>
{
    public void Configure(EntityTypeBuilder<Trip> builder)
    {
        builder.ToTable("Trips");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.RepName).HasMaxLength(200).IsRequired();
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(t => new { t.RepId, t.Date });
        builder.HasIndex(t => new { t.CompanyId, t.Date });

        // رحلة مفتوحة واحدة فقط لكل مندوب، مضمونة في القاعدة نفسها
        builder.HasIndex(t => t.RepId).IsUnique().HasFilter("[Status] = 'Open'").HasDatabaseName("UX_Trips_OpenPerRep");
    }
}

internal sealed class GpsPointConfiguration : IEntityTypeConfiguration<GpsPoint>
{
    public void Configure(EntityTypeBuilder<GpsPoint> builder)
    {
        builder.ToTable("GpsPoints");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Coordinates", "[Latitude] BETWEEN -90 AND 90 AND [Longitude] BETWEEN -180 AND 180");
        builder.HasKey(p => p.Id);
        builder.HasIndex(p => new { p.TripId, p.RecordedAtUtc });
        builder.HasIndex(p => new { p.RepId, p.RecordedAtUtc });
    }
}

internal sealed class VisitConfiguration : IEntityTypeConfiguration<Visit>
{
    public void Configure(EntityTypeBuilder<Visit> builder)
    {
        builder.ToTable("Visits");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.RepName).HasMaxLength(200).IsRequired();
        builder.Property(v => v.CustomerCode).HasMaxLength(20).IsRequired();
        builder.Property(v => v.CustomerName).HasMaxLength(200).IsRequired();
        builder.Property(v => v.ExceptionReason).HasMaxLength(300);
        builder.Property(v => v.Notes).HasMaxLength(500);
        builder.Property(v => v.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(v => v.Outcome).HasConversion<string>().HasMaxLength(20);
        builder.Ignore(v => v.IsException);
        builder.HasIndex(v => new { v.TripId, v.Status });
        builder.HasIndex(v => new { v.CustomerId, v.CheckInAtUtc });
        builder.HasIndex(v => new { v.CompanyId, v.CheckInAtUtc });

        // زيارة مفتوحة واحدة لكل رحلة
        builder.HasIndex(v => v.TripId).IsUnique().HasFilter("[Status] = 'Open'").HasDatabaseName("UX_Visits_OpenPerTrip");
    }
}

internal sealed class FieldAlertConfiguration : IEntityTypeConfiguration<FieldAlert>
{
    public void Configure(EntityTypeBuilder<FieldAlert> builder)
    {
        builder.ToTable("Alerts");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.RepName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.Message).HasMaxLength(500).IsRequired();
        builder.Property(a => a.AcknowledgedByName).HasMaxLength(200);
        builder.Property(a => a.Type).HasConversion<string>().HasMaxLength(30);
        builder.Property(a => a.Severity).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(a => new { a.CompanyId, a.OccurredAtUtc });
        builder.HasIndex(a => new { a.TripId, a.Type });
    }
}

internal sealed class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> builder)
    {
        builder.ToTable("Expenses");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Amount", "[Amount] > 0");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.RepName).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Description).HasMaxLength(300).IsRequired();
        builder.Property(e => e.DecidedByName).HasMaxLength(200);
        builder.Property(e => e.DecisionNote).HasMaxLength(500);
        builder.Property(e => e.Category).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
        builder.OwnsOne(e => e.Attachment, a =>
        {
            a.Property(x => x.StorageKey).HasColumnName("AttachmentKey").HasMaxLength(200);
            a.Property(x => x.FileName).HasColumnName("AttachmentName").HasMaxLength(200);
            a.Property(x => x.ContentType).HasColumnName("AttachmentType").HasMaxLength(100);
        });
        builder.HasIndex(e => new { e.TripId, e.Status });
        builder.HasIndex(e => new { e.CompanyId, e.Date });
    }
}

internal sealed class DailyClosingConfiguration : IEntityTypeConfiguration<DailyClosing>
{
    public void Configure(EntityTypeBuilder<DailyClosing> builder)
    {
        builder.ToTable("DailyClosings");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("ActualCash", "[ActualCash] >= 0 AND [Tolerance] >= 0");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.RepName).HasMaxLength(200).IsRequired();
        builder.Property(c => c.DenominationsJson).HasMaxLength(500);
        builder.Property(c => c.Notes).HasMaxLength(500);
        builder.Property(c => c.DecidedByName).HasMaxLength(200);
        builder.Property(c => c.DecisionNote).HasMaxLength(500);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.Ignore(c => c.WithinTolerance);
        builder.HasIndex(c => c.TripId);
        builder.HasIndex(c => new { c.CompanyId, c.Date });
    }
}

internal sealed class CustodyConfiguration : IEntityTypeConfiguration<Custody>
{
    public void Configure(EntityTypeBuilder<Custody> builder)
    {
        builder.ToTable("Custodies");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Number).HasMaxLength(40).IsRequired();
        builder.Property(c => c.HolderName).HasMaxLength(200).IsRequired();
        builder.Property(c => c.Title).HasMaxLength(150).IsRequired();
        builder.Property(c => c.Description).HasMaxLength(500);
        builder.Property(c => c.RequestedByName).HasMaxLength(200).IsRequired();
        builder.Property(c => c.ApprovedByName).HasMaxLength(200);
        builder.Property(c => c.DeliveredByName).HasMaxLength(200);
        builder.Property(c => c.SettledByName).HasMaxLength(200);
        builder.Property(c => c.SettlementNote).HasMaxLength(500);
        builder.Property(c => c.RejectReason).HasMaxLength(500);
        builder.Property(c => c.Kind).HasConversion<string>().HasMaxLength(10);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.OwnsOne(c => c.DeliveryAttachment, a =>
        {
            a.Property(x => x.StorageKey).HasColumnName("DeliveryKey").HasMaxLength(200);
            a.Property(x => x.FileName).HasColumnName("DeliveryFileName").HasMaxLength(200);
            a.Property(x => x.ContentType).HasColumnName("DeliveryFileType").HasMaxLength(100);
        });
        builder.OwnsOne(c => c.SettlementAttachment, a =>
        {
            a.Property(x => x.StorageKey).HasColumnName("SettlementKey").HasMaxLength(200);
            a.Property(x => x.FileName).HasColumnName("SettlementFileName").HasMaxLength(200);
            a.Property(x => x.ContentType).HasColumnName("SettlementFileType").HasMaxLength(100);
        });
        builder.HasIndex(c => new { c.CompanyId, c.Number }).IsUnique();
        builder.HasIndex(c => new { c.HolderId, c.Status });
    }
}
