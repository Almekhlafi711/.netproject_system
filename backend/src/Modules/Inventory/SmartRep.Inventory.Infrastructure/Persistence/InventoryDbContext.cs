using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.Inventory.Domain.Variances;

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

    public DbSet<TransferVariance> Variances => Set<TransferVariance>();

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

        // حالة الفرق بنطاق تحويلها، ويراها المطلوب رده أيضاً (أمين المستودع لا يرى سيارة المستلم)
        modelBuilder.Entity<TransferVariance>().HasQueryFilter(
            QueryFilters.DataScope,
            v => v.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && v.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && v.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && v.RepId == ScopeUserId)
                     || v.StatementPartyId == ScopeUserId));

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
