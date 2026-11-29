using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.Organization.Domain.Branches;
using SmartRep.Organization.Domain.Companies;
using SmartRep.Organization.Domain.Teams;
using SmartRep.Organization.Domain.Territories;

namespace SmartRep.Organization.Infrastructure.Persistence;

/// <summary>
/// قاعدة بيانات وحدة الهيكل التنظيمي (schema: org).
/// هنا تُعرَّف مرشحات نطاق البيانات (FR-36) لكل جدول: كل استعلام يمر تلقائياً بشرط النطاق.
/// </summary>
public sealed class OrganizationDbContext(DbContextOptions<OrganizationDbContext> options, ICurrentUser currentUser)
    : ModuleDbContext(options, currentUser), IOrganizationDbContext
{
    public const string SchemaName = "org";

    public override string Schema => SchemaName;

    public DbSet<Company> Companies => Set<Company>();

    public DbSet<Branch> Branches => Set<Branch>();

    public DbSet<Territory> Territories => Set<Territory>();

    public DbSet<Team> Teams => Set<Team>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // ---------------- مرشحات نطاق البيانات ----------------
        // الهيكل التنظيمي ليس «بيانات تجارية»، لذلك:
        //  - نطاق الشركة والنطاق الإداري (None) يريان كل فروع شركتهم (مسؤول النظام يحتاجها لإسناد المستخدمين).
        //  - بقية المستويات (فرع/فريق/مندوب/مستودع) ترى فرعها فقط.
        modelBuilder.Entity<Company>().HasQueryFilter(
            QueryFilters.DataScope,
            c => c.Id == ScopeCompanyId);

        modelBuilder.Entity<Branch>().HasQueryFilter(
            QueryFilters.DataScope,
            b => b.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company || CurrentScopeLevel == ScopeLevel.None || b.Id == ScopeBranchId));

        modelBuilder.Entity<Territory>().HasQueryFilter(
            QueryFilters.DataScope,
            t => t.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company || CurrentScopeLevel == ScopeLevel.None || t.BranchId == ScopeBranchId));

        modelBuilder.Entity<Team>().HasQueryFilter(
            QueryFilters.DataScope,
            t => t.CompanyId == ScopeCompanyId
                 && (CurrentScopeLevel == ScopeLevel.Company || CurrentScopeLevel == ScopeLevel.None || t.BranchId == ScopeBranchId));
    }
}
