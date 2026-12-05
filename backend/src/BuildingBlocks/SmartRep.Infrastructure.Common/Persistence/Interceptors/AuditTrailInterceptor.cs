using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using SmartRep.Application.Abstractions.Auditing;
using SmartRep.Infrastructure.Common.Persistence.Auditing;
using SmartRep.SharedKernel.Domain;

namespace SmartRep.Infrastructure.Common.Persistence.Interceptors;

/// <summary>
/// FR-37: يسجّل كل إضافة وتعديل وحذف على كيانات Domain (بحكم <see cref="AuditPolicy"/>: جذراً كان الكيان أو تابعاً، ما لم
/// يُعلَّم «غير مدقق» بسببه) في جدول gov.AuditLogs، مع القيم قبل التغيير وبعده، وجذر ما تغيّر.
/// يُضاف سطر التدقيق إلى نفس الـ DbContext قبل الحفظ، فيُحفظ في نفس المعاملة مع التغيير.
/// </summary>
public sealed class AuditTrailInterceptor(AuditTrail trail) : SaveChangesInterceptor
{
    // حقول حساسة: نسجّل أنها تغيّرت، لكن لا نكتب قيمتها أبداً في السجل
    // (سجل التدقيق يقرؤه مسؤول النظام، ولا يجوز أن يرى تجزئة كلمة مرور أو بصمة أمان)
    private static readonly HashSet<string> SensitiveProperties = new(StringComparer.Ordinal)
    {
        "PasswordHash", "SecurityStamp", "TokenHash", "SecretHash",
    };

    private const string Masked = "***";

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        AddAuditEntries(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        AddAuditEntries(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void AddAuditEntries(DbContext? context)
    {
        if (context is not IModuleDbContext moduleContext)
        {
            return;
        }

        // نأخذ نسخة من القائمة لأننا سنضيف كيانات تدقيق جديدة أثناء المرور عليها
        var entries = context.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted && AuditPolicy.For(e.Metadata).IsAudited)
            .ToList();

        foreach (var entry in entries)
        {
            var audit = CreateEntry(entry, AuditPolicy.For(entry.Metadata), moduleContext.Schema);
            if (audit is not null)
            {
                moduleContext.AuditEntries.Add(audit);
            }
        }
    }

    private AuditEntry? CreateEntry(EntityEntry entry, AuditRule rule, string module)
    {
        var oldValues = new Dictionary<string, object?>();
        var newValues = new Dictionary<string, object?>();
        var changed = new List<string>();

        foreach (var property in entry.Properties.Where(p => !rule.SkippedProperties.Contains(p.Metadata.Name)))
        {
            var name = property.Metadata.Name;
            var sensitive = SensitiveProperties.Contains(name);
            switch (entry.State)
            {
                case EntityState.Added:
                    newValues[name] = sensitive ? Masked : property.CurrentValue;
                    break;
                case EntityState.Deleted:
                    oldValues[name] = sensitive ? Masked : property.OriginalValue;
                    break;
                case EntityState.Modified when property.IsModified && !Equals(property.OriginalValue, property.CurrentValue):
                    oldValues[name] = sensitive ? Masked : property.OriginalValue;
                    newValues[name] = sensitive ? Masked : property.CurrentValue;
                    changed.Add(name);
                    break;
            }
        }

        // تعديل لم يغيّر أي قيمة فعلية: لا داعي لتسجيله
        if (entry.State == EntityState.Modified && changed.Count == 0)
        {
            return null;
        }

        var isSoftDelete = entry.Entity is ISoftDeletable { IsDeleted: true } && changed.Contains(nameof(ISoftDeletable.IsDeleted));
        var action = isSoftDelete ? AuditActions.SoftDelete : entry.State switch
        {
            EntityState.Added => AuditActions.Insert,
            EntityState.Modified => AuditActions.Update,
            _ => AuditActions.Delete,
        };

        var entityId = Values(entry, entry.Metadata.FindPrimaryKey()?.Properties ?? []);
        var rootId = rule.RootKey is { } key ? Values(entry, key.Properties) : entityId;
        return trail.Create(
            action, module, entry.Metadata.ClrType.Name, entityId, (rule.RootType, rootId), oldValues, newValues,
            changed.Count == 0 ? null : string.Join(',', changed));
    }

    /// <summary>قيم مفتاح (مركّب أحياناً)؛ القيم الأصلية للمحذوف.</summary>
    private static string Values(EntityEntry entry, IReadOnlyList<IProperty> properties) =>
        string.Join(',', properties.Select(p =>
        {
            var property = entry.Property(p.Name);
            return (entry.State == EntityState.Deleted ? property.OriginalValue : property.CurrentValue)?.ToString();
        }));
}
