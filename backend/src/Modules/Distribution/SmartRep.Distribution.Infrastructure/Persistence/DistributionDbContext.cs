using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain.Operations;
using SmartRep.Distribution.Domain.Orders;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Infrastructure.Persistence;

/// <summary>
/// قاعدة بيانات قناة الموزعين والوكلاء (schema: dist). النطاق: الإدارة الشركة، ومدير المبيعات فرعه؛
/// المشرف والمندوب لا يديران الشركاء (والصلاحية تمنعهم أصلاً).
/// </summary>
public sealed class DistributionDbContext(DbContextOptions<DistributionDbContext> options, ICurrentUser currentUser)
    : ModuleDbContext(options, currentUser), IDistributionDbContext
{
    public const string SchemaName = "dist";

    public override string Schema => SchemaName;

    public DbSet<PartnerOrder> Orders => Set<PartnerOrder>();

    public DbSet<PartnerOrderLine> OrderLines => Set<PartnerOrderLine>();

    public DbSet<PartnerReceipt> Receipts => Set<PartnerReceipt>();

    public DbSet<PartnerReceiptAllocation> Allocations => Set<PartnerReceiptAllocation>();

    public DbSet<PartnerReturn> Returns => Set<PartnerReturn>();

    public DbSet<PartnerReturnLine> ReturnLines => Set<PartnerReturnLine>();

    public DbSet<Shipment> Shipments => Set<Shipment>();

    public DbSet<PromoCampaign> Campaigns => Set<PromoCampaign>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // الشركة كلها للإدارة، والفرع لمدير المبيعات وأمين مستودعه؛ ما دون ذلك لا يرى قناة الشركاء
        modelBuilder.Entity<PartnerOrder>().HasQueryFilter(QueryFilters.DataScope, x => x.CompanyId == ScopeCompanyId
            && (CurrentScopeLevel == ScopeLevel.Company
                || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && x.BranchId == ScopeBranchId)));
        modelBuilder.Entity<PartnerReceipt>().HasQueryFilter(QueryFilters.DataScope, x => x.CompanyId == ScopeCompanyId
            && (CurrentScopeLevel == ScopeLevel.Company
                || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && x.BranchId == ScopeBranchId)));
        modelBuilder.Entity<PartnerReturn>().HasQueryFilter(QueryFilters.DataScope, x => x.CompanyId == ScopeCompanyId
            && (CurrentScopeLevel == ScopeLevel.Company
                || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && x.BranchId == ScopeBranchId)));
        modelBuilder.Entity<Shipment>().HasQueryFilter(QueryFilters.DataScope, x => x.CompanyId == ScopeCompanyId
            && (CurrentScopeLevel == ScopeLevel.Company
                || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && x.BranchId == ScopeBranchId)));
        modelBuilder.Entity<PromoCampaign>().HasQueryFilter(QueryFilters.DataScope, x => x.CompanyId == ScopeCompanyId
            && (CurrentScopeLevel == ScopeLevel.Company
                || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && x.BranchId == ScopeBranchId)));
    }
}

internal sealed class PartnerOrderConfiguration : IEntityTypeConfiguration<PartnerOrder>
{
    public void Configure(EntityTypeBuilder<PartnerOrder> b)
    {
        b.ToTable("Orders");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        b.HasCheck("Amounts", "[Gross] >= 0 AND [TradeDiscount] >= 0 AND [Tax] >= 0 AND [Total] >= 0 AND [Paid] >= 0");
        b.HasKey(o => o.Id);
        b.Property(o => o.Number).HasMaxLength(40);
        b.Property(o => o.PartnerCode).HasMaxLength(20).IsRequired();
        b.Property(o => o.PartnerName).HasMaxLength(200).IsRequired();
        b.Property(o => o.PartnerKind).HasMaxLength(20).IsRequired();
        b.Property(o => o.IncentiveTiers).HasMaxLength(300);
        b.Property(o => o.RecordedByName).HasMaxLength(200).IsRequired();
        b.Property(o => o.DecidedByName).HasMaxLength(200);
        b.Property(o => o.DecisionNote).HasMaxLength(500);
        b.Property(o => o.Notes).HasMaxLength(500);
        b.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
        b.Ignore(o => o.HeldForLoss);
        foreach (var p in new[] { nameof(PartnerOrder.TradeDiscountPercent), nameof(PartnerOrder.Gross), nameof(PartnerOrder.TradeDiscount), nameof(PartnerOrder.Net),
                     nameof(PartnerOrder.Tax), nameof(PartnerOrder.Total), nameof(PartnerOrder.Cost), nameof(PartnerOrder.Paid), nameof(PartnerOrder.Returned),
                     nameof(PartnerOrder.Balance), nameof(PartnerOrder.ExposureAtCreation), nameof(PartnerOrder.ExpectedNetProfit) })
        {
            b.Property(p).HasPrecision(18, 2);
        }

        b.HasIndex(o => new { o.CompanyId, o.Number }).IsUnique().HasFilter("[Number] IS NOT NULL");
        b.HasIndex(o => new { o.PartnerId, o.Status, o.Balance });
        b.HasIndex(o => new { o.CompanyId, o.OrderDate });
        b.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.OrderId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(o => o.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class PartnerOrderLineConfiguration : IEntityTypeConfiguration<PartnerOrderLine>
{
    public void Configure(EntityTypeBuilder<PartnerOrderLine> b)
    {
        b.ToTable("OrderLines");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        b.HasCheck("Quantity", "[Quantity] > 0");
        b.HasCheck("ReturnedQuantity", "[ReturnedQuantity] >= 0 AND [ReturnedQuantity] <= [Quantity]");
        b.HasKey(l => l.Id);
        b.Property(l => l.ProductCode).HasMaxLength(30).IsRequired();
        b.Property(l => l.ProductName).HasMaxLength(200).IsRequired();
        b.Property(l => l.Category).HasMaxLength(100).IsRequired();
        b.Property(l => l.Unit).HasMaxLength(30).IsRequired();
        b.Property(l => l.Quantity).HasPrecision(18, 3);
        b.Property(l => l.ReturnedQuantity).HasPrecision(18, 3);
        foreach (var p in new[] { nameof(PartnerOrderLine.ListPrice), nameof(PartnerOrderLine.Gross), nameof(PartnerOrderLine.TradeDiscount), nameof(PartnerOrderLine.Net),
                     nameof(PartnerOrderLine.TaxRate), nameof(PartnerOrderLine.Tax), nameof(PartnerOrderLine.LineTotal), nameof(PartnerOrderLine.UnitCost), nameof(PartnerOrderLine.CostAmount) })
        {
            b.Property(p).HasPrecision(18, 4);
        }

        b.Ignore(l => l.UnitNet);
        b.Ignore(l => l.UnitTotal);
        b.HasIndex(l => l.ProductId);
    }
}

internal sealed class PartnerReceiptConfiguration : IEntityTypeConfiguration<PartnerReceipt>
{
    public void Configure(EntityTypeBuilder<PartnerReceipt> b)
    {
        b.ToTable("Receipts");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        b.HasCheck("Amount", "[Amount] > 0");
        b.HasKey(r => r.Id);
        b.Property(r => r.Number).HasMaxLength(40).IsRequired();
        b.Property(r => r.PartnerName).HasMaxLength(200).IsRequired();
        b.Property(r => r.Method).HasMaxLength(20).IsRequired();
        b.Property(r => r.Reference).HasMaxLength(60);
        b.Property(r => r.RecordedByName).HasMaxLength(200).IsRequired();
        b.Property(r => r.Amount).HasPrecision(18, 2);
        b.HasIndex(r => new { r.CompanyId, r.Number }).IsUnique();
        b.HasIndex(r => new { r.PartnerId, r.ReceiptDate });
        b.HasMany(r => r.Allocations).WithOne().HasForeignKey(a => a.ReceiptId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(r => r.Allocations).HasField("_allocations").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class PartnerReceiptAllocationConfiguration : IEntityTypeConfiguration<PartnerReceiptAllocation>
{
    public void Configure(EntityTypeBuilder<PartnerReceiptAllocation> b)
    {
        b.ToTable("ReceiptAllocations");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        b.HasCheck("Amount", "[Amount] > 0");
        b.HasKey(a => a.Id);
        b.Property(a => a.OrderNumber).HasMaxLength(40).IsRequired();
        b.Property(a => a.Amount).HasPrecision(18, 2);
        b.HasIndex(a => a.OrderId);
    }
}

internal sealed class PartnerReturnConfiguration : IEntityTypeConfiguration<PartnerReturn>
{
    public void Configure(EntityTypeBuilder<PartnerReturn> b)
    {
        b.ToTable("Returns");
        b.HasKey(r => r.Id);
        b.Property(r => r.Number).HasMaxLength(40).IsRequired();
        b.Property(r => r.PartnerName).HasMaxLength(200).IsRequired();
        b.Property(r => r.OrderNumber).HasMaxLength(40).IsRequired();
        b.Property(r => r.Reason).HasMaxLength(300).IsRequired();
        b.Property(r => r.RecordedByName).HasMaxLength(200).IsRequired();
        b.Property(r => r.Net).HasPrecision(18, 2);
        b.Property(r => r.Total).HasPrecision(18, 2);
        b.Property(r => r.Cost).HasPrecision(18, 2);
        b.HasIndex(r => new { r.CompanyId, r.Number }).IsUnique();
        b.HasIndex(r => r.OrderId);
        b.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.ReturnId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(r => r.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class PartnerReturnLineConfiguration : IEntityTypeConfiguration<PartnerReturnLine>
{
    public void Configure(EntityTypeBuilder<PartnerReturnLine> b)
    {
        b.ToTable("ReturnLines");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        b.HasCheck("Quantity", "[Quantity] > 0");
        b.HasKey(l => l.Id);
        b.Property(l => l.ProductCode).HasMaxLength(30).IsRequired();
        b.Property(l => l.ProductName).HasMaxLength(200).IsRequired();
        b.Property(l => l.Quantity).HasPrecision(18, 3);
        b.Property(l => l.Net).HasPrecision(18, 2);
        b.Property(l => l.Total).HasPrecision(18, 2);
        b.Property(l => l.UnitCost).HasPrecision(18, 4);
        b.Property(l => l.CostAmount).HasPrecision(18, 2);
    }
}

internal sealed class ShipmentConfiguration : IEntityTypeConfiguration<Shipment>
{
    public void Configure(EntityTypeBuilder<Shipment> b)
    {
        b.ToTable("Shipments");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        b.HasCheck("Cost", "[Cost] >= 0");
        b.HasKey(s => s.Id);
        b.Property(s => s.Number).HasMaxLength(40).IsRequired();
        b.Property(s => s.PartnerName).HasMaxLength(200).IsRequired();
        b.Property(s => s.PartnerKind).HasMaxLength(20).IsRequired();
        b.Property(s => s.Carrier).HasMaxLength(120).IsRequired();
        b.Property(s => s.OrderIds).HasMaxLength(2000).IsRequired();
        b.Property(s => s.OrderNumbers).HasMaxLength(1000).IsRequired();
        b.Property(s => s.Notes).HasMaxLength(300);
        b.Property(s => s.RecordedByName).HasMaxLength(200).IsRequired();
        b.Property(s => s.Cost).HasPrecision(18, 2);
        b.HasIndex(s => new { s.CompanyId, s.Number }).IsUnique();
        b.HasIndex(s => new { s.PartnerId, s.ShipDate });
    }
}

internal sealed class PromoCampaignConfiguration : IEntityTypeConfiguration<PromoCampaign>
{
    public void Configure(EntityTypeBuilder<PromoCampaign> b)
    {
        b.ToTable("Campaigns");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        b.HasCheck("Period", "[EndDate] >= [StartDate] AND [Cost] >= 0");
        b.HasKey(c => c.Id);
        b.Property(c => c.Number).HasMaxLength(40).IsRequired();
        b.Property(c => c.PartnerName).HasMaxLength(200).IsRequired();
        b.Property(c => c.PartnerKind).HasMaxLength(20).IsRequired();
        b.Property(c => c.Name).HasMaxLength(150).IsRequired();
        b.Property(c => c.Description).HasMaxLength(500);
        b.Property(c => c.RecordedByName).HasMaxLength(200).IsRequired();
        b.Property(c => c.Cost).HasPrecision(18, 2);
        b.Ignore(c => c.Days);
        b.HasIndex(c => new { c.CompanyId, c.Number }).IsUnique();
        b.HasIndex(c => new { c.PartnerId, c.StartDate });
    }
}

/// <summary>
/// معاملة واحدة داخل استراتيجية إعادة المحاولة، والرقم الرسمي يُحجز فيها (FR-09) — مثل المبيعات. الطلبية ومرتجعها وأثر
/// اعتمادها تكتب رصيد المستودع في المعاملة نفسها (<see cref="IWarehouseStock"/>)، وهو السطر الذي يكتبه التحميل لسيارات
/// المندوبين أيضاً: تعارض متزامن عليه يعيد العملية كاملة بآخر نسخة مثبتة (<see cref="ConflictRetry"/>)، ولا يصل المستخدم 409 (F5.4).
/// </summary>
internal sealed class DistributionUnitOfWork(DistributionDbContext db, IOrganizationDirectory organization, DistributionClock clock, IdempotencyScope idempotency) : IDistributionUnitOfWork
{
    /// <summary>فهرس «رصيد واحد لكل صنف في كل موقع» في وحدة المخزون: تكراره يعني أن طلباً آخر أنشأ السطر في اللحظة نفسها.</summary>
    private const string StockBalanceIndex = "IX_Balances_LocationId_ProductId";

    private readonly Dictionary<Guid, string> _branchCodes = [];

    public Task<Result<T>> InTransactionAsync<T>(Func<DbTransaction, Task<Result<T>>> work, CancellationToken cancellationToken) =>
        ConflictRetry.InTransactionAsync(
            db,
            async transaction =>
            {
                var result = await work(transaction.GetDbTransaction());

                // F7.1: الطلب المفتاحي يدّعي حجزه في المعاملة نفسها قبل التزامها؛ إن استولى عليه طلب آخر أُلغي كل شيء
                if (result.IsSuccess)
                {
                    await idempotency.ClaimAsync(transaction.GetDbTransaction(), cancellationToken);
                }

                return result;
            },
            cancellationToken,
            StockBalanceIndex);

    public async Task<string> NextNumberAsync(string documentType, Guid branchId, CancellationToken cancellationToken)
    {
        if (!_branchCodes.TryGetValue(branchId, out var code))
        {
            code = await organization.GetBranchCodeAsync(branchId, cancellationToken);
            _branchCodes[branchId] = code;
        }

        return await DocumentNumbering.NextAsync(db, documentType, code, clock.Today.Year, cancellationToken);
    }
}
