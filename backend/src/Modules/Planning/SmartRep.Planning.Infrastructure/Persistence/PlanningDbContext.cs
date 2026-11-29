using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Planning.Application.Abstractions;
using SmartRep.Planning.Domain.RoutePlans;
using SmartRep.Planning.Domain.Targets;

namespace SmartRep.Planning.Infrastructure.Persistence;

/// <summary>
/// قاعدة بيانات وحدة التخطيط (schema: planning). نطاق البيانات:
/// الشركة كلها، أو الفرع، أو الفريق (المشرف)، أو المندوب لخططه وأهدافه فقط.
/// </summary>
public sealed class PlanningDbContext(DbContextOptions<PlanningDbContext> options, ICurrentUser currentUser)
    : ModuleDbContext(options, currentUser), IPlanningDbContext
{
    public const string SchemaName = "planning";

    public override string Schema => SchemaName;

    public DbSet<RoutePlan> RoutePlans => Set<RoutePlan>();

    public DbSet<RoutePlanStop> RoutePlanStops => Set<RoutePlanStop>();

    public DbSet<SalesTarget> SalesTargets => Set<SalesTarget>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<RoutePlan>().HasQueryFilter(
            QueryFilters.DataScope,
            p => p.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || (CurrentScopeLevel == ScopeLevel.Branch && p.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && p.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && p.RepId == ScopeUserId)));

        modelBuilder.Entity<SalesTarget>().HasQueryFilter(
            QueryFilters.DataScope,
            t => t.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || (CurrentScopeLevel == ScopeLevel.Branch && t.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && t.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && t.RepId == ScopeUserId)));
    }
}

internal sealed class RoutePlanConfiguration : IEntityTypeConfiguration<RoutePlan>
{
    public void Configure(EntityTypeBuilder<RoutePlan> builder)
    {
        builder.ToTable("RoutePlans");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Period", "[EndDate] >= [StartDate]");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Title).HasMaxLength(150).IsRequired();
        builder.Property(p => p.RepName).HasMaxLength(200).IsRequired();
        builder.Property(p => p.PreparedByName).HasMaxLength(200).IsRequired();
        builder.Property(p => p.ReviewedByName).HasMaxLength(200);
        builder.Property(p => p.ReviewNote).HasMaxLength(500);
        builder.Property(p => p.Period).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(p => new { p.RepId, p.StartDate, p.EndDate });
        builder.HasIndex(p => new { p.CompanyId, p.BranchId, p.Status });

        builder.HasMany(p => p.Stops).WithOne().HasForeignKey(s => s.RoutePlanId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Stops).HasField("_stops").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class RoutePlanStopConfiguration : IEntityTypeConfiguration<RoutePlanStop>
{
    public void Configure(EntityTypeBuilder<RoutePlanStop> builder)
    {
        builder.ToTable("RoutePlanStops");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.CustomerCode).HasMaxLength(20).IsRequired();
        builder.Property(s => s.CustomerName).HasMaxLength(200).IsRequired();
        builder.Property(s => s.Purpose).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.Notes).HasMaxLength(300);
        builder.Property(s => s.Latitude).HasPrecision(9, 6);
        builder.Property(s => s.Longitude).HasPrecision(9, 6);
        builder.HasIndex(s => new { s.RoutePlanId, s.Date, s.Sequence });
        builder.HasIndex(s => new { s.CustomerId, s.Date });
    }
}

internal sealed class SalesTargetConfiguration : IEntityTypeConfiguration<SalesTarget>
{
    public void Configure(EntityTypeBuilder<SalesTarget> builder)
    {
        builder.ToTable("SalesTargets");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Targets", "[AmountTarget] >= 0 AND [QuantityTarget] >= 0");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.RepName).HasMaxLength(200).IsRequired();
        builder.Property(t => t.SetByName).HasMaxLength(200).IsRequired();
        builder.Property(t => t.ApprovedByName).HasMaxLength(200);
        builder.Property(t => t.Notes).HasMaxLength(500);
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);

        // هدف واحد لكل مندوب في الشهر
        builder.HasIndex(t => new { t.RepId, t.Month }).IsUnique().HasFilter("[IsDeleted] = 0");

        builder.HasMany(t => t.Lines).WithOne().HasForeignKey(l => l.SalesTargetId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class TargetLineConfiguration : IEntityTypeConfiguration<TargetLine>
{
    public void Configure(EntityTypeBuilder<TargetLine> builder)
    {
        builder.ToTable("TargetLines");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Targets", "[Amount] >= 0 AND [Quantity] >= 0");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Category).HasMaxLength(80).IsRequired();
    }
}
