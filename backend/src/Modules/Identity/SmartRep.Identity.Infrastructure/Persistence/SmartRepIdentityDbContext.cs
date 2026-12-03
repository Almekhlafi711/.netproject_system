using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Auditing;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain.Access;
using SmartRep.Identity.Domain.Devices;
using SmartRep.Identity.Domain.SignIns;
using SmartRep.Identity.Domain.Tokens;
using SmartRep.Identity.Domain.Users;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Infrastructure.Common.Persistence.Outbox;
using SmartRep.SharedKernel.Results;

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

    public DbSet<SignInEvent> SignInEvents => Set<SignInEvent>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    // EnableRetryOnFailure لا يقبل معاملة يبدأها المستخدم إلا داخل الاستراتيجية (مثل وحدتي المبيعات والتوزيع)
    public Task<TResult> InTransactionAsync<TResult>(Func<Task<TResult>> work, CancellationToken cancellationToken)
        where TResult : Result
    {
        var strategy = Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async () =>
        {
            ChangeTracker.Clear();
            await using var transaction = await Database.BeginTransactionAsync(cancellationToken);
            var result = await work();
            if (result.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                ChangeTracker.Clear();
                return result;
            }

            await transaction.CommitAsync(cancellationToken);
            return result;
        });
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema(SchemaName);

        // أسماء جداول واضحة بدل الأسماء الافتراضية AspNetUsers...
        builder.Entity<AppUser>(b =>
        {
            b.ToTable("Users");
            b.Property(u => u.FullName).HasMaxLength(150).IsRequired();
            b.HasIndex(u => u.CompanyId);
            b.HasIndex(u => u.TeamId);
            b.HasMany(u => u.UserRoles).WithOne(ur => ur.User).HasForeignKey(ur => ur.UserId).IsRequired();
        });

        builder.Entity<AppRole>(b =>
        {
            b.ToTable("Roles");
            b.Property(r => r.ArabicName).HasMaxLength(100).IsRequired();
            b.HasMany(r => r.UserRoles).WithOne(ur => ur.Role).HasForeignKey(ur => ur.RoleId).IsRequired();
            b.HasMany(r => r.Claims).WithOne(c => c.Role).HasForeignKey(c => c.RoleId).IsRequired();
        });

        builder.Entity<AppUserRole>().ToTable("UserRoles");
        builder.Entity<AppRoleClaim>().ToTable("RoleClaims");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("UserClaims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("UserLogins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("UserTokens");

        builder.Entity<RefreshToken>(b =>
        {
            b.ToTable("RefreshTokens");
            b.HasKey(t => t.Id);
            b.Property(t => t.TokenHash).HasMaxLength(100).IsRequired();
            b.Property(t => t.DeviceId).HasMaxLength(100).IsRequired();
            b.Property(t => t.CreatedByIp).HasMaxLength(64);
            b.Property(t => t.RevokedReason).HasMaxLength(50);

            // البحث دائماً بالتجزئة، فهي فريدة ومفهرسة
            b.HasIndex(t => t.TokenHash).IsUnique();
            b.HasIndex(t => t.FamilyId);
            b.HasIndex(t => new { t.UserId, t.RevokedAtUtc });
            b.HasOne<AppUser>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<UserDevice>(b =>
        {
            b.ToTable("UserDevices");
            b.HasKey(d => d.Id);
            b.Property(d => d.DeviceId).HasMaxLength(100).IsRequired();
            b.Property(d => d.DeviceName).HasMaxLength(150);
            b.Property(d => d.Platform).HasMaxLength(20).IsRequired();
            b.HasIndex(d => new { d.UserId, d.DeviceId }).IsUnique();
            b.HasOne<AppUser>().WithMany().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<PermissionGrant>(b =>
        {
            b.ToTable("PermissionGrants");
            b.HasKey(g => g.Id);
            b.Property(g => g.Permission).HasMaxLength(PermissionGrant.PermissionMaxLength).IsUnicode(false).IsRequired();
            b.Property(g => g.Reason).HasMaxLength(PermissionGrant.ReasonMaxLength).IsRequired();
            b.Property(g => g.GrantedByName).HasMaxLength(PermissionGrant.NameMaxLength).IsRequired();
            b.Property(g => g.RevokedByName).HasMaxLength(PermissionGrant.NameMaxLength);
            b.Property(g => g.RevokeReason).HasMaxLength(PermissionGrant.ReasonMaxLength);
            b.Property(g => g.Status).HasConversion<string>().HasMaxLength(10);

            // المستخدمون لا يُحذفون (يُوقفون)، فالمنح يبقى أثراً دائماً على الممنوح والمانح والساحب
            b.HasOne<AppUser>().WithMany().HasForeignKey(g => g.UserId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<AppUser>().WithMany().HasForeignKey(g => g.GrantedById).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<AppUser>().WithMany().HasForeignKey(g => g.RevokedById).OnDelete(DeleteBehavior.Restrict);

            // منح سارٍ واحد لكل موظف وصلاحية مهما تزامن مانحان؛ والفهرس نفسه يخدم حساب الصلاحيات عند كل إصدار توكن
            b.HasIndex(g => new { g.UserId, g.Permission })
                .IsUnique()
                .HasFilter("[Status] = N'Active'")
                .IncludeProperties(g => g.ExpiresAtUtc)
                .HasDatabaseName("UX_PermissionGrants_Active");

            // المهمة الدورية تقرأ السارية ذات المدة فقط
            b.HasIndex(g => g.ExpiresAtUtc)
                .HasFilter("[Status] = N'Active' AND [ExpiresAtUtc] IS NOT NULL")
                .HasDatabaseName("IX_PermissionGrants_Expiring");
            b.HasIndex(g => new { g.CompanyId, g.GrantedAtUtc });

            b.HasCheck("Reason", $"LEN([Reason]) >= {PermissionGrant.ReasonMinLength}");
            b.HasCheck("Expiry", "[ExpiresAtUtc] IS NULL OR [ExpiresAtUtc] > [GrantedAtUtc]");
            b.HasCheck("Ended", "([Status] = N'Active' AND [EndedAtUtc] IS NULL) OR ([Status] <> N'Active' AND [EndedAtUtc] IS NOT NULL)");
            b.HasCheck(
                "Revocation",
                "([Status] = N'Revoked' AND [RevokedById] IS NOT NULL AND [RevokedByName] IS NOT NULL AND [RevokeReason] IS NOT NULL) " +
                "OR ([Status] <> N'Revoked' AND [RevokedById] IS NULL AND [RevokedByName] IS NULL AND [RevokeReason] IS NULL)");
        });

        builder.Entity<TeamMembershipChange>(b =>
        {
            b.ToTable("TeamChanges");
            b.HasKey(c => c.Id);
            b.Property(c => c.UserName).HasMaxLength(150).IsRequired();
            b.Property(c => c.Kind).HasMaxLength(20).IsRequired();
            b.Property(c => c.ChangedByName).HasMaxLength(150).IsRequired();
            b.Property(c => c.Reason).HasMaxLength(300);
            b.HasIndex(c => new { c.BranchId, c.AtUtc });
            b.HasIndex(c => c.UserId);
        });

        builder.Entity<SignInEvent>(b =>
        {
            b.ToTable("SignInEvents");
            b.HasKey(e => e.Id);
            b.Property(e => e.UserName).HasMaxLength(SignInEvent.UserNameMaxLength).IsRequired();
            b.Property(e => e.Outcome).HasConversion<string>().HasMaxLength(SignInEvent.OutcomeMaxLength);
            b.Property(e => e.IpAddress).HasMaxLength(SignInEvent.IpAddressMaxLength);
            b.Property(e => e.DeviceId).HasMaxLength(SignInEvent.DeviceIdMaxLength).IsRequired();
            b.Property(e => e.Platform).HasMaxLength(SignInEvent.PlatformMaxLength).IsRequired();

            // القائمة بالأحدث (والشركة والنتيجة مضمّنتان: العدّ والفلترة من الفهرس دون الرجوع للجدول)، وسجل حساب بعينه،
            // وحذف ما تجاوز مدة الاحتفاظ
            b.HasIndex(e => e.CreatedAtUtc).IncludeProperties(e => new { e.CompanyId, e.Outcome });
            b.HasIndex(e => new { e.UserId, e.CreatedAtUtc });

            // الاسم غير الموجود وحده بلا حساب، وكل نتيجة غيره لحساب بعينه (قيم النتيجة نفسها يقيّدها قيد التعداد الآلي)
            b.HasCheck(
                "AccountMatchesOutcome",
                "([Outcome] = N'UnknownUser' AND [UserId] IS NULL AND [CompanyId] IS NULL) OR ([Outcome] <> N'UnknownUser' AND [UserId] IS NOT NULL)");
        });

        ModuleModel.ConfigureShared(builder, SchemaName, ownsAuditLog: false);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModuleModel.ConfigureConventions(configurationBuilder);
}
