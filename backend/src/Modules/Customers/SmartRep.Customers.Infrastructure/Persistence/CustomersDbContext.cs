using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Domain.Customers;
using SmartRep.Customers.Domain.Partners;
using SmartRep.Customers.Domain.Prospects;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Customers.Infrastructure.Persistence;

/// <summary>
/// قاعدة بيانات وحدة العملاء (schema: crm). هنا يُطبَّق نطاق البيانات (FR-36، BR-01) على العملاء:
///  - الشركة: كل عملاء الشركة.        - الفرع: عملاء الفرع.
///  - الفريق (المشرف): عملاء مناديب فريقه + عملاء الفرع غير المسندين (ليتمكن من إسنادهم).
///  - المندوب: العملاء المسندون إليه حالياً فقط.
///  - الإداري (None) والمستودع: لا شيء (BR-03).
/// </summary>
public sealed class CustomersDbContext(DbContextOptions<CustomersDbContext> options, ICurrentUser currentUser)
    : ModuleDbContext(options, currentUser), ICustomersDbContext
{
    public const string SchemaName = "crm";

    public override string Schema => SchemaName;

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<CustomerAssignment> CustomerAssignments => Set<CustomerAssignment>();

    public DbSet<TargetCustomer> TargetCustomers => Set<TargetCustomer>();

    public DbSet<Partner> Partners => Set<Partner>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Customer>().HasQueryFilter(
            QueryFilters.DataScope,
            c => c.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || (CurrentScopeLevel == ScopeLevel.Branch && c.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && (c.CurrentTeamId == ScopeTeamId || (c.CurrentRepId == null && c.BranchId == ScopeBranchId)))
                     || (CurrentScopeLevel == ScopeLevel.Own && c.CurrentRepId == ScopeUserId)));

        // المستهدف: المندوب يرى ما رفعه، والمشرف ما رفعه فريقه
        modelBuilder.Entity<TargetCustomer>().HasQueryFilter(
            QueryFilters.DataScope,
            p => p.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || (CurrentScopeLevel == ScopeLevel.Branch && p.BranchId == ScopeBranchId)
                     || (CurrentScopeLevel == ScopeLevel.Team && (p.SubmittedByTeamId == ScopeTeamId || p.SubmittedById == ScopeUserId))
                     || (CurrentScopeLevel == ScopeLevel.Own && p.SubmittedById == ScopeUserId)));

        // الشركاء على مستوى الفرع لكل الأدوار التجارية داخل الفرع
        modelBuilder.Entity<Partner>().HasQueryFilter(
            QueryFilters.DataScope,
            p => p.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company
                     || (CurrentScopeLevel != ScopeLevel.None && CurrentScopeLevel != ScopeLevel.Warehouse && p.BranchId == ScopeBranchId)));
    }
}

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("CreditLimit", "[CreditLimit] >= 0");
        builder.HasCheck("PaymentTermDays", "[PaymentTermDays] >= 0");
        builder.HasCheck("GeofenceMeters", "[GeofenceMeters] > 0");
        builder.HasCheck("Coordinates", "([Latitude] IS NULL OR [Latitude] BETWEEN -90 AND 90) AND ([Longitude] IS NULL OR [Longitude] BETWEEN -180 AND 180)");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Code).HasMaxLength(20).IsRequired();
        builder.Property(c => c.Name).HasMaxLength(200).IsRequired();
        builder.Property(c => c.LegalName).HasMaxLength(200);
        builder.Property(c => c.Segment).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.StatusReason).HasMaxLength(300);
        builder.Property(c => c.CreditHoldReason).HasMaxLength(300);
        builder.Property(c => c.ContactPerson).HasMaxLength(120);
        builder.Property(c => c.Phone).HasMaxLength(30);
        builder.Property(c => c.City).HasMaxLength(80);
        builder.Property(c => c.Address).HasMaxLength(300);
        builder.Property(c => c.TaxNumber).HasMaxLength(50);
        builder.Property(c => c.CommercialRegister).HasMaxLength(50);
        builder.Property(c => c.Notes).HasMaxLength(1000);
        builder.Property(c => c.CurrentRepName).HasMaxLength(200);

        // الإحداثيات بدقة ستة أرقام عشرية (≈ 10 سم)، تكفي للتحقق الجغرافي من الزيارة
        builder.Property(c => c.Latitude).HasPrecision(9, 6);
        builder.Property(c => c.Longitude).HasPrecision(9, 6);

        builder.HasIndex(c => new { c.CompanyId, c.Code }).IsUnique();
        builder.HasIndex(c => new { c.CompanyId, c.BranchId, c.Status });
        builder.HasIndex(c => c.CurrentRepId);
        builder.HasIndex(c => c.CurrentTeamId);

        builder.HasMany(c => c.Assignments).WithOne().HasForeignKey(a => a.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(c => c.Assignments).HasField("_assignments").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class CustomerAssignmentConfiguration : IEntityTypeConfiguration<CustomerAssignment>
{
    public void Configure(EntityTypeBuilder<CustomerAssignment> builder)
    {
        builder.ToTable("CustomerAssignments");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Period", "[ValidTo] IS NULL OR [ValidTo] >= [ValidFrom]");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.RepName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.PreviousRepName).HasMaxLength(200);
        builder.Property(a => a.AssignedByName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.Reason).HasMaxLength(300);
        builder.Property(a => a.DebtResponsibility).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(a => new { a.CustomerId, a.ValidFrom });
        builder.HasIndex(a => new { a.RepId, a.ValidTo });

        // BR-04 في القاعدة نفسها: إسناد «حالي» واحد فقط لكل عميل
        builder.HasIndex(a => a.CustomerId).IsUnique().HasFilter("[ValidTo] IS NULL").HasDatabaseName("UX_CustomerAssignments_Current");
    }
}

internal sealed class TargetCustomerConfiguration : IEntityTypeConfiguration<TargetCustomer>
{
    public void Configure(EntityTypeBuilder<TargetCustomer> builder)
    {
        builder.ToTable("TargetCustomers");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Name).HasMaxLength(200).IsRequired();
        builder.Property(p => p.Segment).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.ContactPerson).HasMaxLength(120);
        builder.Property(p => p.Phone).HasMaxLength(30);
        builder.Property(p => p.City).HasMaxLength(80);
        builder.Property(p => p.Address).HasMaxLength(300);
        builder.Property(p => p.Notes).HasMaxLength(1000);
        builder.Property(p => p.SubmittedByName).HasMaxLength(200).IsRequired();
        builder.Property(p => p.ReviewedByName).HasMaxLength(200);
        builder.Property(p => p.ReviewNote).HasMaxLength(500);
        builder.Property(p => p.Latitude).HasPrecision(9, 6);
        builder.Property(p => p.Longitude).HasPrecision(9, 6);
        builder.HasIndex(p => new { p.CompanyId, p.BranchId, p.Status });
        builder.HasIndex(p => p.SubmittedById);
    }
}

internal sealed class PartnerConfiguration : IEntityTypeConfiguration<Partner>
{
    public void Configure(EntityTypeBuilder<Partner> builder)
    {
        builder.ToTable("Partners");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("TradeDiscountPercent", "[TradeDiscountPercent] BETWEEN 0 AND 100");
        builder.HasCheck("CreditLimit", "[CreditLimit] >= 0");
        builder.HasCheck("PaymentTermDays", "[PaymentTermDays] >= 0");
        builder.HasCheck("Contract", "[ContractEnd] IS NULL OR [ContractEnd] >= [ContractStart]");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Code).HasMaxLength(20).IsRequired();
        builder.Property(p => p.Name).HasMaxLength(200).IsRequired();
        builder.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.ContactPerson).HasMaxLength(120);
        builder.Property(p => p.Phone).HasMaxLength(30);
        builder.Property(p => p.City).HasMaxLength(80);
        builder.Property(p => p.Address).HasMaxLength(300);
        builder.Property(p => p.Notes).HasMaxLength(1000);
        builder.Property(p => p.CreditHoldReason).HasMaxLength(300);
        builder.HasIndex(p => new { p.CompanyId, p.Code }).IsUnique();

        builder.HasMany(p => p.Tiers).WithOne().HasForeignKey(t => t.PartnerId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Tiers).HasField("_tiers").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class PartnerIncentiveTierConfiguration : IEntityTypeConfiguration<PartnerIncentiveTier>
{
    public void Configure(EntityTypeBuilder<PartnerIncentiveTier> builder)
    {
        builder.ToTable("PartnerIncentiveTiers");
        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Tier", "[MinQuantity] > 0 AND [BonusPercent] > 0 AND [BonusPercent] <= 100");
        builder.HasKey(t => t.Id);
    }
}
