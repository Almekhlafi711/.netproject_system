using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Application.Abstractions.Auditing;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Infrastructure.Common.Persistence.Interceptors;

/// <summary>
/// FR-37: يسجّل كل إضافة وتعديل وحذف على الكيانات القابلة للتدقيق (<see cref="IAuditable"/>)
/// في جدول gov.AuditLogs، مع القيم قبل التغيير وبعده.
/// يُضاف سطر التدقيق إلى نفس الـ DbContext قبل الحفظ، فيُحفظ في نفس المعاملة مع التغيير.
/// </summary>
public sealed class AuditTrailInterceptor(
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IHttpContextAccessor httpContextAccessor) : SaveChangesInterceptor
{
    // حقول لا معنى لتسجيلها (تتغير تلقائياً مع كل حفظ)
    private static readonly HashSet<string> IgnoredProperties = new(StringComparer.Ordinal)
    {
        "RowVersion", "ConcurrencyStamp", nameof(IAuditable.ModifiedAtUtc), nameof(IAuditable.ModifiedBy),

        // توقيتات المزامنة بيانات تشغيلية: التغيير الحقيقي القادم من نظام الشركة يُسجَّل بحقوله نفسها
        nameof(IExternallyOwned.SyncedAtUtc), nameof(IExternallyOwned.SourceModifiedAtUtc),
    };

    // حقول حساسة: نسجّل أنها تغيّرت، لكن لا نكتب قيمتها أبداً في السجل
    // (سجل التدقيق يقرؤه مسؤول النظام، ولا يجوز أن يرى تجزئة كلمة مرور أو بصمة أمان)
    private static readonly HashSet<string> SensitiveProperties = new(StringComparer.Ordinal)
    {
        "PasswordHash", "SecurityStamp", "TokenHash", "SecretHash",
    };

    private const string Masked = "***";

    // نحفظ النص العربي مقروءاً في السجل (الافتراضي يحوّله إلى رموز هروب)، مع إبقاء ترميز رموز HTML الخطرة
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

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

        var httpContext = httpContextAccessor.HttpContext;
        var now = timeProvider.GetUtcNow().UtcDateTime;

        // نأخذ نسخة من القائمة لأننا سنضيف كيانات تدقيق جديدة أثناء المرور عليها
        var entries = context.ChangeTracker.Entries()
            .Where(e => e.Entity is IAuditable
                        && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        foreach (var entry in entries)
        {
            var audit = CreateEntry(entry, moduleContext.Schema, now, httpContext);
            if (audit is not null)
            {
                moduleContext.AuditEntries.Add(audit);
            }
        }
    }

    private AuditEntry? CreateEntry(EntityEntry entry, string module, DateTime now, HttpContext? httpContext)
    {
        var oldValues = new Dictionary<string, object?>();
        var newValues = new Dictionary<string, object?>();
        var changed = new List<string>();

        foreach (var property in entry.Properties.Where(p => !IgnoredProperties.Contains(p.Metadata.Name)))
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

        return new AuditEntry
        {
            Id = SequentialGuid.New(),
            TimestampUtc = now,
            UserId = currentUser.Scope.UserId,
            UserName = currentUser.IsAuthenticated ? currentUser.FullName : "system",
            Action = isSoftDelete ? "SoftDelete" : entry.State.ToString() switch
            {
                "Added" => "Insert",
                "Modified" => "Update",
                _ => "Delete",
            },
            Module = module,
            EntityType = entry.Metadata.ClrType.Name,
            EntityId = entry.Properties.FirstOrDefault(p => p.Metadata.IsPrimaryKey())?.CurrentValue?.ToString() ?? string.Empty,
            OldValues = oldValues.Count == 0 ? null : JsonSerializer.Serialize(oldValues, JsonOptions),
            NewValues = newValues.Count == 0 ? null : JsonSerializer.Serialize(newValues, JsonOptions),
            ChangedColumns = changed.Count == 0 ? null : string.Join(',', changed),
            CorrelationId = httpContext?.TraceIdentifier,
            IpAddress = httpContext?.Connection.RemoteIpAddress?.ToString(),
        };
    }
}
