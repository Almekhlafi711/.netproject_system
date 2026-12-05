using Microsoft.EntityFrameworkCore;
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
