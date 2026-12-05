using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using SmartRep.Application.Abstractions.Auditing;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Persistence.Outbox;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.Infrastructure.Common.Persistence;

/// <summary>
/// ما يجب أن يوفره DbContext أي وحدة حتى تعمل معه الـ Interceptors المشتركة
/// (التدقيق والـ Outbox). أغلب الوحدات ترث <see cref="ModuleDbContext"/> الذي ينفّذها جاهزة؛
/// ووحدة الهوية تنفّذها بنفسها لأنها ترث IdentityDbContext من ASP.NET Core Identity.
/// </summary>
public interface IModuleDbContext
{
    /// <summary>اسم schema الوحدة في قاعدة البيانات.</summary>
    string Schema { get; }

    DbSet<OutboxMessage> OutboxMessages { get; }

    DbSet<AuditEntry> AuditEntries { get; }
}

/// <summary>
/// الأساس المشترك لـ DbContext كل وحدة. كل وحدة تملك:
///  - schema خاصاً بها في نفس قاعدة البيانات (مثل org و sales)، فلا تتداخل جداول الوحدات.
///  - جدول Outbox خاصاً بها لأحداثها.
/// ويضيف هذا الأساس تلقائياً لكل الكيانات: مرشح الحذف المنطقي، وعمود rowversion للتزامن،
/// ودقة موحدة للأرقام العشرية.
/// </summary>
public abstract class ModuleDbContext(DbContextOptions options, ICurrentUser currentUser)
    : DbContext(options), IModuleDbContext, IUnitOfWork
{
    public abstract string Schema { get; }

    /// <summary>
    /// جدول سجل التدقيق واحد للنظام كله (gov.AuditLogs) وتملكه وحدة الحوكمة.
    /// بقية الوحدات تكتب فيه ضمن معاملتها، لكنها لا تُنشئه في Migrations الخاصة بها.
    /// </summary>
    protected virtual bool OwnsAuditLog => false;

    /// <summary>نطاق بيانات المستخدم الحالي، تستخدمه الوحدات في مرشحات <see cref="QueryFilters.DataScope"/>.</summary>
    protected DataScope CurrentScope => currentUser.IsAuthenticated ? currentUser.Scope : DataScope.Empty;

    // خصائص بسيطة تُستخدم داخل تعابير المرشحات. EF Core يحوّلها إلى معاملات (Parameters)
    // تُقرأ من جديد مع كل استعلام، فيأخذ كل طلب نطاق مستخدمه هو.
    protected ScopeLevel CurrentScopeLevel => CurrentScope.Level;

    protected Guid? ScopeCompanyId => CurrentScope.CompanyId;

    protected Guid? ScopeBranchId => CurrentScope.BranchId;

    protected Guid? ScopeTeamId => CurrentScope.TeamId;

    protected Guid? ScopeUserId => CurrentScope.UserId;

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        // تحميل كل إعدادات الجداول (IEntityTypeConfiguration) من مجمّع الوحدة نفسها
        modelBuilder.ApplyConfigurationsFromAssembly(GetType().Assembly);

        ModuleModel.ConfigureShared(modelBuilder, Schema, OwnsAuditLog);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModuleModel.ConfigureConventions(configurationBuilder);
}

/// <summary>
/// إعدادات النموذج المشتركة بين كل الوحدات، في مكان واحد يستدعيه كل DbContext.
/// </summary>
public static class ModuleModel
{
    public static void ConfigureShared(ModelBuilder modelBuilder, string schema, bool ownsAuditLog)
    {
        ConfigureOutbox(modelBuilder, schema);
        ConfigureAuditLog(modelBuilder, ownsAuditLog);
        ApplyConventions(modelBuilder);
        CheckConstraints.AddEnumChecks(modelBuilder);
    }

    public static void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // NFR-10: دقة موحدة لكل المبالغ والكميات في القاعدة
        configurationBuilder.Properties<decimal>().HavePrecision(18, 4);
        configurationBuilder.Properties<decimal?>().HavePrecision(18, 4);

        // كل الأوقات تُخزَّن UTC. لكن SQL Server لا يحفظ «نوع» الوقت، فيعود من القاعدة بلا علامة UTC
        // ويفسّره المتصفح كتوقيت محلي فيُخطئ بفرق المنطقة الزمنية. نعلّمه UTC صراحةً عند القراءة.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    private sealed class UtcDateTimeConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>(
        v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private sealed class NullableUtcDateTimeConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime?, DateTime?>(
        v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

    private static void ConfigureOutbox(ModelBuilder modelBuilder, string schema) =>
        modelBuilder.Entity<OutboxMessage>(b =>
        {
            b.ToTable("OutboxMessages", schema);
            b.HasKey(m => m.Id);
            b.Property(m => m.Type).HasMaxLength(500);
            b.Property(m => m.Error).HasMaxLength(4000);

            // فهرس مُرشَّح: معالج الـ Outbox يقرأ الرسائل غير المعالجة فقط، فيبقى الفهرس صغيراً وسريعاً
            b.HasIndex(m => m.OccurredOnUtc).HasFilter("[ProcessedOnUtc] IS NULL");
        });

    private static void ConfigureAuditLog(ModelBuilder modelBuilder, bool ownsAuditLog) =>
        modelBuilder.Entity<AuditEntry>(b =>
        {
            if (ownsAuditLog)
            {
                b.ToTable("AuditLogs", "gov");
            }
            else
            {
                b.ToTable("AuditLogs", "gov", t => t.ExcludeFromMigrations());
            }

            b.HasKey(a => a.Id);
            b.Property(a => a.Action).HasMaxLength(20);
            b.Property(a => a.Module).HasMaxLength(50);
            b.Property(a => a.EntityType).HasMaxLength(200);
            b.Property(a => a.EntityId).HasMaxLength(100);
            b.Property(a => a.RootEntityType).HasMaxLength(200);
            b.Property(a => a.RootEntityId).HasMaxLength(100);
            b.Property(a => a.UserName).HasMaxLength(256);
            b.Property(a => a.ChangedColumns).HasMaxLength(2000);
            b.Property(a => a.CorrelationId).HasMaxLength(100);
            b.Property(a => a.IpAddress).HasMaxLength(64);
            b.HasIndex(a => new { a.EntityType, a.EntityId });

            // «ما الذي تغيّر في هذه القائمة بأسطرها» (F3.12)
            b.HasIndex(a => new { a.RootEntityType, a.RootEntityId });
            b.HasIndex(a => a.TimestampUtc);
        });

    private static void ApplyConventions(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes().Where(e => e.BaseType is null).ToList())
        {
            var clrType = entityType.ClrType;

            // المعرّفات تُولَّد في طبقة النطاق (SequentialGuid) لا في القاعدة ولا في EF.
            // بدون هذا، الكيان الابن الجديد المضاف لجذر موجود (رسالة لمحادثة، نسخة لمستند مؤرشف)
            // يظنه EF موجوداً مسبقاً لأن مفتاحه غير فارغ، فيرسل UPDATE بدل INSERT.
            var key = entityType.FindPrimaryKey();
            if (key is { Properties: [{ ClrType: var keyType, Name: "Id" }] } && keyType == typeof(Guid))
            {
                modelBuilder.Entity(clrType).Property("Id").ValueGeneratedNever();
            }

            // التزامن المتفائل: لو عدّل مستخدمان نفس السجل معاً، يُرفض حفظ الثاني بدل أن يمسح تعديل الأول
            if (typeof(AggregateRoot).IsAssignableFrom(clrType))
            {
                modelBuilder.Entity(clrType).Property<byte[]>("RowVersion").IsRowVersion();
            }

            // الحذف المنطقي: e => !e.IsDeleted  يُطبَّق تلقائياً على كل استعلام
            if (typeof(ISoftDeletable).IsAssignableFrom(clrType))
            {
                var parameter = Expression.Parameter(clrType, "e");
                var body = Expression.Not(Expression.Property(parameter, nameof(ISoftDeletable.IsDeleted)));
                modelBuilder.Entity(clrType).HasQueryFilter(QueryFilters.SoftDelete, Expression.Lambda(body, parameter));
            }

            if (typeof(IExternallyOwned).IsAssignableFrom(clrType))
            {
                ConfigureExternallyOwned(modelBuilder, entityType);
            }
        }
    }

    /// <summary>
    /// أعمدة الربط بأنظمة الشركة (ADR-0004): أطوال ثابتة، وفهرس فريد يمنع تكرار السجل نفسه مهما أُعيدت دفعة المزامنة.
    /// الفهرس مرشَّح بالسجلات المربوطة فقط، فالسجلات المحلية القديمة (بلا معرّف خارجي) لا تتعارض.
    /// </summary>
    private static void ConfigureExternallyOwned(ModelBuilder modelBuilder, IMutableEntityType entityType)
    {
        var builder = modelBuilder.Entity(entityType.ClrType);
        builder.Property(nameof(IExternallyOwned.ExternalId)).HasMaxLength(ExternalOwnership.ExternalIdMaxLength).IsUnicode(false);
        builder.Property(nameof(IExternallyOwned.SourceSystem)).HasMaxLength(SourceSystems.MaxLength).IsUnicode(false);

        string[] keys = entityType.FindProperty("CompanyId") is null
            ? [nameof(IExternallyOwned.SourceSystem), nameof(IExternallyOwned.ExternalId)]
            : ["CompanyId", nameof(IExternallyOwned.SourceSystem), nameof(IExternallyOwned.ExternalId)];
        builder.HasIndex(keys)
            .IsUnique()
            .HasFilter($"[{nameof(IExternallyOwned.ExternalId)}] IS NOT NULL")
            .HasDatabaseName($"UX_{entityType.GetTableName()}_External");
    }
}
