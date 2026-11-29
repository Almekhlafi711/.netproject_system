using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Profitability.Application.Abstractions;
using SmartRep.Profitability.Domain.Costs;
using SmartRep.Profitability.Domain.Forecasting;
using SmartRep.Profitability.Domain.Ledger;

namespace SmartRep.Profitability.Infrastructure.Persistence;

/// <summary>
/// قاعدة بيانات وحدة الربحية (schema: profit): معاملات التكلفة بنسخها، ودفتر قيود الربح، وإنذارات الخسارة.
/// نطاق البيانات (FR-36): المشرف فريقه، ومدير المبيعات فرعه، والإدارة الشركة كلها.
/// </summary>
public sealed class ProfitabilityDbContext(DbContextOptions<ProfitabilityDbContext> options, ICurrentUser currentUser)
    : ModuleDbContext(options, currentUser), IProfitabilityDbContext
{
    public const string SchemaName = "profit";

    public override string Schema => SchemaName;

    public DbSet<CostParameter> CostParameters => Set<CostParameter>();

    public DbSet<ProfitEntry> Entries => Set<ProfitEntry>();

    public DbSet<ProfitAlert> Alerts => Set<ProfitAlert>();

    public DbSet<ProfitPosting> Postings => Set<ProfitPosting>();

    public DbSet<CreditAccrual> CreditAccruals => Set<CreditAccrual>();

    public DbSet<ProfitForecast> Forecasts => Set<ProfitForecast>();

    public DbSet<Recommendation> Recommendations => Set<Recommendation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<CostParameter>().HasQueryFilter(QueryFilters.DataScope, x => x.CompanyId == ScopeCompanyId);

        modelBuilder.Entity<ProfitEntry>().HasQueryFilter(
            QueryFilters.DataScope,
            x => x.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && x.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && x.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && x.RepId == ScopeUserId)));

        // التنبؤ والتوصية لمركز ربحية: المشرف يرى مناديب فريقه، والمندوب نفسه، ومدير المبيعات فرعه (والشركاء على مستوى الفرع)
        modelBuilder.Entity<ProfitForecast>().HasQueryFilter(
            QueryFilters.DataScope,
            x => x.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && x.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && x.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && x.CenterId == ScopeUserId)));

        modelBuilder.Entity<Recommendation>().HasQueryFilter(
            QueryFilters.DataScope,
            x => x.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && x.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && x.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && x.CenterId == ScopeUserId)));

        modelBuilder.Entity<ProfitAlert>().HasQueryFilter(
            QueryFilters.DataScope,
            x => x.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && x.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && x.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && x.RepId == ScopeUserId)));
    }
}

internal sealed class CostParameterConfiguration : IEntityTypeConfiguration<CostParameter>
{
    public void Configure(EntityTypeBuilder<CostParameter> builder)
    {
        builder.ToTable("CostParameters");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Period", "[EffectiveTo] IS NULL OR [EffectiveTo] >= [EffectiveFrom]");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Key).HasMaxLength(60).IsRequired();
        builder.Property(p => p.Value).HasPrecision(18, 4);
        builder.Property(p => p.SetByName).HasMaxLength(200).IsRequired();
        builder.Property(p => p.Note).HasMaxLength(300);

        // نسخة واحدة تبدأ في يوم معيّن لكل معامل (لا تداخل)
        builder.HasIndex(p => new { p.CompanyId, p.Key, p.EffectiveFrom }).IsUnique();
    }
}

internal sealed class ProfitEntryConfiguration : IEntityTypeConfiguration<ProfitEntry>
{
    public void Configure(EntityTypeBuilder<ProfitEntry> builder)
    {
        builder.ToTable("ProfitEntries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.RepName).HasMaxLength(200);
        builder.Property(e => e.CustomerName).HasMaxLength(200);
        builder.Property(e => e.Channel).HasMaxLength(12).HasDefaultValue("Direct").IsRequired();
        builder.Property(e => e.PartnerName).HasMaxLength(200);
        builder.Property(e => e.ProductName).HasMaxLength(200);
        builder.Property(e => e.Category).HasMaxLength(100);
        builder.Property(e => e.SourceNumber).HasMaxLength(40).IsRequired();
        builder.Property(e => e.Source).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Component).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Amount).HasPrecision(18, 2);
        builder.Property(e => e.Quantity).HasPrecision(18, 3);
        builder.Property(e => e.Basis).HasMaxLength(400);
        builder.Property(e => e.ParameterRefs).HasMaxLength(200);

        // التقارير تجمع بالفترة ثم بالبُعد؛ وتفصيل العملية بمعرّفها؛ وإقفال الرحلة يجد فواتيرها وزياراتها
        builder.HasIndex(e => new { e.CompanyId, e.Date }).IncludeProperties(e => new { e.Component, e.Amount, e.RepId, e.CustomerId, e.ProductId, e.Channel, e.PartnerId });
        builder.HasIndex(e => new { e.PartnerId, e.Date });
        builder.HasIndex(e => e.SourceId);
        builder.HasIndex(e => e.TripId);
        builder.HasIndex(e => new { e.RepId, e.Date });
        builder.HasIndex(e => e.VisitId);
    }
}

internal sealed class ProfitAlertConfiguration : IEntityTypeConfiguration<ProfitAlert>
{
    public void Configure(EntityTypeBuilder<ProfitAlert> builder)
    {
        builder.ToTable("ProfitAlerts");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.RepName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.CustomerName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.InvoiceNumber).HasMaxLength(40).IsRequired();
        builder.Property(a => a.NetSales).HasPrecision(18, 2);
        builder.Property(a => a.NetProfit).HasPrecision(18, 2);
        builder.Property(a => a.Reasons).HasMaxLength(600).IsRequired();
        builder.Property(a => a.AcknowledgedByName).HasMaxLength(200);
        builder.HasIndex(a => a.InvoiceId).IsUnique();
        builder.HasIndex(a => new { a.CompanyId, a.AcknowledgedAtUtc });
    }
}

internal sealed class ProfitPostingConfiguration : IEntityTypeConfiguration<ProfitPosting>
{
    public void Configure(EntityTypeBuilder<ProfitPosting> builder)
    {
        builder.ToTable("ProfitPostings");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Kind).HasMaxLength(10).IsRequired();

        // ضمان المعالجة مرة واحدة حتى مع تكرار الحدث أو تزامن معالجين
        builder.HasIndex(p => new { p.Kind, p.SourceId }).IsUnique();
    }
}

internal sealed class CreditAccrualConfiguration : IEntityTypeConfiguration<CreditAccrual>
{
    public void Configure(EntityTypeBuilder<CreditAccrual> builder)
    {
        builder.ToTable("CreditAccruals");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Accrued).HasPrecision(18, 4);
        builder.Ignore(a => a.AccruedLateDays);
        builder.HasIndex(a => a.DocumentId).IsUnique();
    }
}

internal sealed class ProfitForecastConfiguration : IEntityTypeConfiguration<ProfitForecast>
{
    public void Configure(EntityTypeBuilder<ProfitForecast> builder)
    {
        builder.ToTable("Forecasts");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.CenterKind).HasMaxLength(12).IsRequired();
        builder.Property(f => f.CenterName).HasMaxLength(200).IsRequired();
        builder.Property(f => f.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(f => f.PrimaryCause).HasConversion<string>().HasMaxLength(20);
        builder.Property(f => f.Causes).HasMaxLength(2000);
        builder.Property(f => f.Pattern).HasMaxLength(500);
        builder.Property(f => f.PeriodNetProfit).HasPrecision(18, 2);
        builder.Property(f => f.WeeklyAverage).HasPrecision(18, 2);
        builder.Property(f => f.SlopePerWeek).HasPrecision(18, 2);
        builder.Property(f => f.ForecastNetProfit).HasPrecision(18, 2);

        // «آخر تنبؤ لكل مركز» هو الاستعلام الدائم
        builder.HasIndex(f => new { f.CompanyId, f.IsLatest, f.CenterId });
    }
}

internal sealed class RecommendationConfiguration : IEntityTypeConfiguration<Recommendation>
{
    public void Configure(EntityTypeBuilder<Recommendation> builder)
    {
        builder.ToTable("Recommendations");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.CenterKind).HasMaxLength(12).IsRequired();
        builder.Property(r => r.CenterName).HasMaxLength(200).IsRequired();
        builder.Property(r => r.Action).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Cause).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(12);
        builder.Property(r => r.Title).HasMaxLength(200).IsRequired();
        builder.Property(r => r.Rationale).HasMaxLength(2000).IsRequired();
        builder.Property(r => r.ExpectedMonthlyImpact).HasPrecision(18, 2);
        builder.Property(r => r.ReviewedByName).HasMaxLength(200);
        builder.Property(r => r.DismissReason).HasMaxLength(500);
        builder.Property(r => r.DecidedByName).HasMaxLength(200);
        builder.Property(r => r.DecisionNote).HasMaxLength(500);
        builder.Property(r => r.AppliedResult).HasMaxLength(500);
        builder.HasIndex(r => new { r.CompanyId, r.Status });
        builder.HasIndex(r => new { r.CenterId, r.Action });
    }
}
