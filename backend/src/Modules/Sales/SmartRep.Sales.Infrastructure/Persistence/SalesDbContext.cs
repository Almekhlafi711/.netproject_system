using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Domain.Credit;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Receipts;
using SmartRep.Sales.Domain.Returns;

namespace SmartRep.Sales.Infrastructure.Persistence;

/// <summary>
/// قاعدة بيانات وحدة المبيعات (schema: sales). نطاق البيانات (FR-36):
/// المندوب مستنداته، والمشرف فريقه، ومدير المبيعات فرعه، والإدارة الشركة.
/// </summary>
public sealed class SalesDbContext(DbContextOptions<SalesDbContext> options, ICurrentUser currentUser)
    : ModuleDbContext(options, currentUser), ISalesDbContext
{
    public const string SchemaName = "sales";

    public override string Schema => SchemaName;

    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();

    public DbSet<Receipt> Receipts => Set<Receipt>();

    public DbSet<ReceiptAllocation> ReceiptAllocations => Set<ReceiptAllocation>();

    public DbSet<SalesReturn> Returns => Set<SalesReturn>();

    public DbSet<CreditNote> CreditNotes => Set<CreditNote>();

    public DbSet<CustomerErpBalance> CustomerErpBalances => Set<CustomerErpBalance>();

    public void Detach(object entity) => Entry(entity).State = EntityState.Detached;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Invoice>().HasQueryFilter(
            QueryFilters.DataScope,
            x => x.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && x.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && x.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && x.RepId == ScopeUserId)));

        modelBuilder.Entity<Receipt>().HasQueryFilter(
            QueryFilters.DataScope,
            x => x.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && x.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && x.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && x.RepId == ScopeUserId)));

        modelBuilder.Entity<SalesReturn>().HasQueryFilter(
            QueryFilters.DataScope,
            x => x.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && x.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && x.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && x.RepId == ScopeUserId)));

        modelBuilder.Entity<CreditNote>().HasQueryFilter(
            QueryFilters.DataScope,
            x => x.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || ((CurrentScopeLevel == ScopeLevel.Branch || CurrentScopeLevel == ScopeLevel.Warehouse) && x.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && x.TeamId == ScopeTeamId)
                     || (CurrentScopeLevel == ScopeLevel.Own && x.RepId == ScopeUserId)));
    }
}

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable("Invoices");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Amounts", "[GrossAmount] >= 0 AND [DiscountAmount] >= 0 AND [NetAmount] >= 0 AND [TaxAmount] >= 0 AND [Total] >= 0");
        builder.HasCheck("PaidAmount", "[PaidAmount] >= 0");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Number).HasMaxLength(40);
        builder.Property(i => i.RepName).HasMaxLength(200).IsRequired();
        builder.Property(i => i.CustomerCode).HasMaxLength(20).IsRequired();
        builder.Property(i => i.CustomerName).HasMaxLength(200).IsRequired();
        builder.Property(i => i.PriceListName).HasMaxLength(120);
        builder.Property(i => i.DecidedByName).HasMaxLength(200);
        builder.Property(i => i.DecisionNote).HasMaxLength(500);
        builder.Property(i => i.Notes).HasMaxLength(500);
        builder.Property(i => i.PaymentType).HasConversion<string>().HasMaxLength(10);
        builder.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.CreditSource).HasConversion<string>().HasMaxLength(10);

        // FR-09: لا يتكرر رقم رسمي، والفواتير المعلّقة بلا رقم
        builder.HasIndex(i => new { i.CompanyId, i.Number }).IsUnique().HasFilter("[Number] IS NOT NULL");

        // F7.1: الفاتورة نفسها لا تُنشأ مرتين وإن وصلت بمفتاح طلب آخر
        builder.HasIndex(i => new { i.CompanyId, i.DocumentId }).IsUnique();
        builder.Property(i => i.SourceHash).HasMaxLength(64).IsFixedLength().IsUnicode(false);

        // الذمم المفتوحة للعميل (التحصيل والفحص الائتماني) وقوائم المندوب اليومية
        builder.HasIndex(i => new { i.CustomerId, i.Status, i.Balance });
        builder.HasIndex(i => new { i.RepId, i.InvoiceDate });
        builder.HasIndex(i => new { i.CompanyId, i.InvoiceDate });
        builder.HasMany(i => i.Lines).WithOne().HasForeignKey(l => l.InvoiceId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(i => i.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class InvoiceLineConfiguration : IEntityTypeConfiguration<InvoiceLine>
{
    public void Configure(EntityTypeBuilder<InvoiceLine> builder)
    {
        builder.ToTable("InvoiceLines");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Quantity", "[Quantity] > 0");
        builder.HasCheck("ReturnedQuantity", "[ReturnedQuantity] >= 0 AND [ReturnedQuantity] <= [Quantity]");
        builder.HasCheck("DiscountPercent", "[DiscountPercent] BETWEEN 0 AND 100");
        builder.HasCheck("TaxRate", "[TaxRate] BETWEEN 0 AND 100");
        builder.HasCheck("Amounts", "[UnitPrice] >= 0 AND [NetAmount] >= 0 AND [TaxAmount] >= 0");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.ProductCode).HasMaxLength(30).IsRequired();
        builder.Property(l => l.ProductName).HasMaxLength(200).IsRequired();
        builder.Property(l => l.Category).HasMaxLength(100).IsRequired();
        builder.Property(l => l.Unit).HasMaxLength(30).IsRequired();
        builder.Property(l => l.AutoRuleName).HasMaxLength(120);
        builder.Ignore(l => l.UnitGross);
        builder.HasIndex(l => l.ProductId);
    }
}

internal sealed class ReceiptConfiguration : IEntityTypeConfiguration<Receipt>
{
    public void Configure(EntityTypeBuilder<Receipt> builder)
    {
        builder.ToTable("Receipts");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Amount", "[Amount] > 0");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Number).HasMaxLength(40).IsRequired();
        builder.Property(r => r.RepName).HasMaxLength(200).IsRequired();
        builder.Property(r => r.CustomerCode).HasMaxLength(20).IsRequired();
        builder.Property(r => r.CustomerName).HasMaxLength(200).IsRequired();
        builder.Property(r => r.Reference).HasMaxLength(60);
        builder.Property(r => r.Notes).HasMaxLength(500);
        builder.Property(r => r.Method).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(r => new { r.CompanyId, r.Number }).IsUnique();
        builder.HasIndex(r => new { r.CompanyId, r.DocumentId }).IsUnique();
        builder.Property(r => r.SourceHash).HasMaxLength(64).IsFixedLength().IsUnicode(false);
        builder.HasIndex(r => r.CustomerId);
        builder.HasIndex(r => new { r.RepId, r.ReceiptDate });
        builder.HasMany(r => r.Allocations).WithOne().HasForeignKey(a => a.ReceiptId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Allocations).HasField("_allocations").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ReceiptAllocationConfiguration : IEntityTypeConfiguration<ReceiptAllocation>
{
    public void Configure(EntityTypeBuilder<ReceiptAllocation> builder)
    {
        builder.ToTable("ReceiptAllocations");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Amount", "[Amount] > 0");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.InvoiceNumber).HasMaxLength(40).IsRequired();
        builder.HasIndex(a => a.InvoiceId);
    }
}

internal sealed class SalesReturnConfiguration : IEntityTypeConfiguration<SalesReturn>
{
    public void Configure(EntityTypeBuilder<SalesReturn> builder)
    {
        builder.ToTable("Returns");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Number).HasMaxLength(40);
        builder.Property(r => r.RepName).HasMaxLength(200).IsRequired();
        builder.Property(r => r.CustomerCode).HasMaxLength(20).IsRequired();
        builder.Property(r => r.CustomerName).HasMaxLength(200).IsRequired();
        builder.Property(r => r.InvoiceNumber).HasMaxLength(40).IsRequired();
        builder.Property(r => r.Reason).HasMaxLength(300).IsRequired();
        builder.Property(r => r.DecidedByName).HasMaxLength(200);
        builder.Property(r => r.DecisionNote).HasMaxLength(500);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(r => new { r.CompanyId, r.Number }).IsUnique().HasFilter("[Number] IS NOT NULL");
        builder.HasIndex(r => new { r.CompanyId, r.DocumentId }).IsUnique();
        builder.Property(r => r.SourceHash).HasMaxLength(64).IsFixedLength().IsUnicode(false);
        builder.HasIndex(r => new { r.InvoiceId, r.Status });
        builder.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.SalesReturnId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ReturnLineConfiguration : IEntityTypeConfiguration<ReturnLine>
{
    public void Configure(EntityTypeBuilder<ReturnLine> builder)
    {
        builder.ToTable("ReturnLines");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Quantity", "[Quantity] > 0");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.ProductCode).HasMaxLength(30).IsRequired();
        builder.Property(l => l.ProductName).HasMaxLength(200).IsRequired();
        builder.Property(l => l.Unit).HasMaxLength(30).IsRequired();
        builder.Property(l => l.Condition).HasConversion<string>().HasMaxLength(10);
    }
}

internal sealed class CreditNoteConfiguration : IEntityTypeConfiguration<CreditNote>
{
    public void Configure(EntityTypeBuilder<CreditNote> builder)
    {
        builder.ToTable("CreditNotes");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Amount", "[Amount] > 0");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Number).HasMaxLength(40).IsRequired();
        builder.Property(c => c.CustomerCode).HasMaxLength(20).IsRequired();
        builder.Property(c => c.CustomerName).HasMaxLength(200).IsRequired();
        builder.Property(c => c.InvoiceNumber).HasMaxLength(40).IsRequired();
        builder.Property(c => c.Reason).HasMaxLength(300).IsRequired();
        builder.Property(c => c.IssuedByName).HasMaxLength(200);
        builder.Ignore(c => c.IsAdjustment);
        builder.HasIndex(c => c.InvoiceId);
        builder.HasIndex(c => new { c.CompanyId, c.Number }).IsUnique();
        builder.HasIndex(c => c.CustomerId);
    }
}

internal sealed class CustomerErpBalanceConfiguration : IEntityTypeConfiguration<CustomerErpBalance>
{
    public void Configure(EntityTypeBuilder<CustomerErpBalance> builder)
    {
        builder.ToTable("CustomerErpBalances");
        builder.HasKey(b => b.Id);

        // سطر واحد لكل عميل: القراءتان المتزامنتان لا تنشئان سطرين
        builder.HasIndex(b => b.CustomerId).IsUnique();
        builder.HasIndex(b => b.CompanyId);
    }
}
