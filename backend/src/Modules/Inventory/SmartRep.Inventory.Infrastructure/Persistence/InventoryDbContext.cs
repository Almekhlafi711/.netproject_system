using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;

namespace SmartRep.Inventory.Infrastructure.Persistence;

/// <summary>
/// قاعدة بيانات وحدة المخزون (schema: inv). نطاق البيانات:
///  - الشركة: كل المواقع.     - الفرع وأمين المستودع: مواقع الفرع.
///  - المشرف: سيارات فريقه + مستودعات فرعه.     - المندوب: سيارته فقط.
/// </summary>
public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options, ICurrentUser currentUser)
    : ModuleDbContext(options, currentUser), IInventoryDbContext
{
    public const string SchemaName = "inv";

    public override string Schema => SchemaName;

    public DbSet<StockLocation> Locations => Set<StockLocation>();

    public DbSet<StockMovement> Movements => Set<StockMovement>();

    public DbSet<StockBalance> Balances => Set<StockBalance>();

    public DbSet<StockTransfer> Transfers => Set<StockTransfer>();

    public DbSet<StockRequest> Requests => Set<StockRequest>();

    public DbSet<StockCount> Counts => Set<StockCount>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<StockLocation>().HasQueryFilter(
            QueryFilters.DataScope,
            l => l.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && l.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && l.BranchId == ScopeBranchId && (l.TeamId == ScopeTeamId || l.RepId == null))
                     || (CurrentScopeLevel == ScopeLevel.Own && l.RepId == ScopeUserId)));

        modelBuilder.Entity<StockBalance>().HasQueryFilter(
            QueryFilters.DataScope,
            b => b.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && b.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && b.BranchId == ScopeBranchId && (b.TeamId == ScopeTeamId || b.RepId == null))
                     || (CurrentScopeLevel == ScopeLevel.Own && b.RepId == ScopeUserId)));

        modelBuilder.Entity<StockMovement>().HasQueryFilter(
            QueryFilters.DataScope,
            m => m.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && m.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && m.BranchId == ScopeBranchId && (m.TeamId == ScopeTeamId || m.RepId == null))
                     || (CurrentScopeLevel == ScopeLevel.Own && m.RepId == ScopeUserId)));

        modelBuilder.Entity<StockTransfer>().HasQueryFilter(
            QueryFilters.DataScope,
            t => t.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && t.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && t.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && t.RepId == ScopeUserId)));

        modelBuilder.Entity<StockRequest>().HasQueryFilter(
            QueryFilters.DataScope,
            r => r.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && r.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && r.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && r.RepId == ScopeUserId)));

        modelBuilder.Entity<StockCount>().HasQueryFilter(
            QueryFilters.DataScope,
            c => c.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && c.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && c.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && c.RepId == ScopeUserId)));
    }
}

internal sealed class StockLocationConfiguration : IEntityTypeConfiguration<StockLocation>
{
    public void Configure(EntityTypeBuilder<StockLocation> builder)
    {
        builder.ToTable("Locations");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Code).HasMaxLength(20).IsRequired();
        builder.Property(l => l.Name).HasMaxLength(120).IsRequired();
        builder.Property(l => l.RepName).HasMaxLength(200);
        builder.Property(l => l.PlateNumber).HasMaxLength(20);
        builder.Property(l => l.Kind).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(l => new { l.CompanyId, l.Code }).IsUnique();
        builder.HasIndex(l => l.RepId);
    }
}

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        // F5.3: لا حركة صفرية، والتعديل والحذف ممنوعان بمشغّل في القاعدة (Migration F5_3_InventoryGuards)
        builder.ToTable("Movements", t => t.HasCheckConstraint("CK_Movements_Quantity", "[Quantity] <> 0"));
        builder.HasKey(m => m.Id);
        builder.Property(m => m.ProductCode).HasMaxLength(30).IsRequired();
        builder.Property(m => m.ProductName).HasMaxLength(200).IsRequired();
        builder.Property(m => m.DocumentKind).HasMaxLength(20).IsRequired();
        builder.Property(m => m.DocumentNumber).HasMaxLength(40).IsRequired();
        builder.Property(m => m.ByName).HasMaxLength(200).IsRequired();
        builder.Property(m => m.ResponsibleName).HasMaxLength(200);
        builder.Property(m => m.Type).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(m => new { m.LocationId, m.ProductId, m.OccurredAtUtc });
        builder.HasIndex(m => new { m.DocumentId });
        builder.HasIndex(m => new { m.CompanyId, m.OccurredAtUtc });
    }
}

internal sealed class StockBalanceConfiguration : IEntityTypeConfiguration<StockBalance>
{
    public void Configure(EntityTypeBuilder<StockBalance> builder)
    {
        // F5.3: الرصيد لا يكون سالباً ولو تجاوز مسارٌ الدفتر
        builder.ToTable("Balances", t => t.HasCheckConstraint("CK_Balances_Quantity", "[Quantity] >= 0"));
        builder.HasKey(b => b.Id);

        // رصيد واحد لكل صنف في كل موقع
        builder.HasIndex(b => new { b.LocationId, b.ProductId }).IsUnique();
    }
}

internal sealed class StockTransferConfiguration : IEntityTypeConfiguration<StockTransfer>
{
    public void Configure(EntityTypeBuilder<StockTransfer> builder)
    {
        builder.ToTable("Transfers");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Number).HasMaxLength(40).IsRequired();
        builder.Property(t => t.FromName).HasMaxLength(120).IsRequired();
        builder.Property(t => t.ToName).HasMaxLength(120).IsRequired();
        builder.Property(t => t.DispatchedByName).HasMaxLength(200).IsRequired();
        builder.Property(t => t.ReceivedByName).HasMaxLength(200);
        builder.Property(t => t.SettledByName).HasMaxLength(200);
        builder.Property(t => t.ReceiveNote).HasMaxLength(500);
        builder.Property(t => t.VarianceReason).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.ResponsibleName).HasMaxLength(200);
        builder.Property(t => t.RecountNote).HasMaxLength(800);
        builder.Property(t => t.Notes).HasMaxLength(500);
        builder.Property(t => t.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
        builder.Ignore(t => t.VarianceQuantity);
        builder.Ignore(t => t.VarianceLines);
        builder.HasIndex(t => new { t.CompanyId, t.Number }).IsUnique();
        builder.HasIndex(t => new { t.ToLocationId, t.Status });
        builder.HasMany(t => t.Lines).WithOne().HasForeignKey(l => l.StockTransferId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class TransferLineConfiguration : IEntityTypeConfiguration<TransferLine>
{
    public void Configure(EntityTypeBuilder<TransferLine> builder)
    {
        builder.ToTable("TransferLines");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Quantities", "[Dispatched] >= 0 AND ([Received] IS NULL OR [Received] >= 0)");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.ProductCode).HasMaxLength(30).IsRequired();
        builder.Property(l => l.ProductName).HasMaxLength(200).IsRequired();
        builder.Ignore(l => l.Product);
    }
}

internal sealed class StockRequestConfiguration : IEntityTypeConfiguration<StockRequest>
{
    public void Configure(EntityTypeBuilder<StockRequest> builder)
    {
        builder.ToTable("Requests");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Number).HasMaxLength(40).IsRequired();
        builder.Property(r => r.RepName).HasMaxLength(200).IsRequired();
        builder.Property(r => r.VanName).HasMaxLength(120).IsRequired();
        builder.Property(r => r.WarehouseName).HasMaxLength(120).IsRequired();
        builder.Property(r => r.Notes).HasMaxLength(500);
        builder.Property(r => r.RejectReason).HasMaxLength(500);
        builder.Property(r => r.HandledByName).HasMaxLength(200);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(r => new { r.CompanyId, r.Number }).IsUnique();
        builder.HasIndex(r => new { r.RepId, r.Status });
        builder.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.StockRequestId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class RequestLineConfiguration : IEntityTypeConfiguration<RequestLine>
{
    public void Configure(EntityTypeBuilder<RequestLine> builder)
    {
        builder.ToTable("RequestLines");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Quantity", "[Quantity] > 0");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.ProductCode).HasMaxLength(30).IsRequired();
        builder.Property(l => l.ProductName).HasMaxLength(200).IsRequired();
    }
}

internal sealed class StockCountConfiguration : IEntityTypeConfiguration<StockCount>
{
    public void Configure(EntityTypeBuilder<StockCount> builder)
    {
        builder.ToTable("Counts");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Number).HasMaxLength(40).IsRequired();
        builder.Property(c => c.LocationName).HasMaxLength(120).IsRequired();
        builder.Property(c => c.CountedByName).HasMaxLength(200).IsRequired();
        builder.Property(c => c.ReviewedByName).HasMaxLength(200);
        builder.Property(c => c.ReviewNote).HasMaxLength(500);
        builder.Property(c => c.Notes).HasMaxLength(500);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(c => new { c.CompanyId, c.Number }).IsUnique();
        builder.HasIndex(c => new { c.LocationId, c.Status });
        builder.HasMany(c => c.Lines).WithOne().HasForeignKey(l => l.StockCountId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class CountLineConfiguration : IEntityTypeConfiguration<CountLine>
{
    public void Configure(EntityTypeBuilder<CountLine> builder)
    {
        builder.ToTable("CountLines");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("CountedQuantity", "[CountedQuantity] >= 0");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.ProductCode).HasMaxLength(30).IsRequired();
        builder.Property(l => l.ProductName).HasMaxLength(200).IsRequired();
        builder.Ignore(l => l.Difference);
        builder.Ignore(l => l.Product);
    }
}
