using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Auditing;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain.Access;
using SmartRep.Identity.Domain.Devices;
using SmartRep.Identity.Domain.Salespersons;
using SmartRep.Identity.Domain.Tokens;
using SmartRep.Identity.Domain.Users;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Infrastructure.Common.Persistence.Outbox;

namespace SmartRep.Identity.Infrastructure.Persistence;

/// <summary>
/// قاعدة بيانات الهوية (schema: identity). ترث IdentityDbContext القياسي لتحصل على جداول
/// المستخدمين والأدوار الجاهزة، وتنفّذ IModuleDbContext لتعمل معها آليات التدقيق والـ Outbox المشتركة.
/// </summary>
public sealed class SmartRepIdentityDbContext(DbContextOptions<SmartRepIdentityDbContext> options)
    : IdentityDbContext<AppUser, AppRole, Guid, IdentityUserClaim<Guid>, AppUserRole, IdentityUserLogin<Guid>, AppRoleClaim, IdentityUserToken<Guid>>(options),
      IIdentityDbContext,
      IModuleDbContext
{
    public const string SchemaName = "identity";

    public string Schema => SchemaName;

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<UserDevice> UserDevices => Set<UserDevice>();

    public DbSet<TeamMembershipChange> TeamChanges => Set<TeamMembershipChange>();

    public DbSet<PermissionGrant> PermissionGrants => Set<PermissionGrant>();

    public DbSet<Salesperson> Salespersons => Set<Salesperson>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema(SchemaName);

        // إعداد كل جدول في ملفه (Persistence/Configurations)
        builder.ApplyConfigurationsFromAssembly(typeof(SmartRepIdentityDbContext).Assembly);

        // بقية جداول ASP.NET Identity بأسماء واضحة بدل AspNetUserRoles...
        builder.Entity<AppUserRole>().ToTable("UserRoles");
        builder.Entity<AppRoleClaim>().ToTable("RoleClaims");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("UserClaims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("UserLogins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("UserTokens");

        ModuleModel.ConfigureShared(builder, SchemaName, ownsAuditLog: false);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModuleModel.ConfigureConventions(configurationBuilder);
}
