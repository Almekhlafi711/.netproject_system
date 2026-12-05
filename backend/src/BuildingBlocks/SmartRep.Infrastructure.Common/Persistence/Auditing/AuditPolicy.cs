using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using SmartRep.SharedKernel.Domain;

namespace SmartRep.Infrastructure.Common.Persistence.Auditing;

/// <summary>حكم التدقيق لنوع كيان: هل يُدقَّق، وبأي جذر، وما الخصائص التي لا تُكتب.</summary>
/// <param name="NotAuditedReason">سبب إخراجه من السجل، أو null إن كان يُدقَّق.</param>
/// <param name="RootType">اسم نوع الجذر (نوعه نفسه إن كان جذراً).</param>
/// <param name="RootKey">العلاقة إلى الجذر (خصائص المفتاح عند التابع)، أو null إن كان جذر نفسه.</param>
/// <param name="SkippedProperties">خصائص لا تُكتب ولا يُعد تغيّرها تعديلاً.</param>
/// <param name="Problem">ما يمنع حسم الجذر (يتبع أكثر من كيان مثلاً)؛ يُفشل اختبار المعمارية.</param>
public sealed record AuditRule(
    string? NotAuditedReason,
    string RootType,
    IForeignKey? RootKey,
    IReadOnlySet<string> SkippedProperties,
    string? Problem = null)
{
    public bool IsAudited => NotAuditedReason is null;
}

/// <summary>
/// FR-37 (F3.12): كل كيان في Domain يُدقَّق، جذراً كان أو تابعاً، ما لم يحمل <see cref="NotAuditedAttribute"/> بسببه.
/// والتابع يُكتب بجذره: الأب الذي يملكه (علاقة الملكية أو مجموعة الأبناء في الأب)، وإلا علاقته الإلزامية المحذوفة بحذف
/// أبيه، وإلا <see cref="AuditRootAttribute"/> حين يتبع أكثر من كيان. يُحسب الحكم مرة لكل نوع.
/// </summary>
public static class AuditPolicy
{
    /// <summary>خصائص تتغير تلقائياً مع كل حفظ أو مزامنة: لا معنى لتسجيلها.</summary>
    private static readonly string[] AlwaysSkipped =
    [
        "RowVersion", "ConcurrencyStamp", nameof(IAuditable.ModifiedAtUtc), nameof(IAuditable.ModifiedBy),

        // توقيتات المزامنة بيانات تشغيلية: التغيير الحقيقي القادم من نظام الشركة يُسجَّل بحقوله نفسها
        nameof(IExternallyOwned.SyncedAtUtc), nameof(IExternallyOwned.SourceModifiedAtUtc),
    ];

    private const string OutsideDomain = "خارج Domain: سجل تقني للبنية (التدقيق نفسه، الـ Outbox) أو نوع من إطار الهوية لا نستخدمه";

    private static readonly ConcurrentDictionary<IReadOnlyEntityType, AuditRule> Rules = new();

    public static AuditRule For(IEntityType entityType) => Rules.GetOrAdd(entityType, Build);

    /// <summary>كيان من طبقة Domain في إحدى الوحدات.</summary>
    public static bool IsDomainEntity(Type clrType) =>
        clrType.Assembly.GetName().Name is { } name
        && name.StartsWith("SmartRep.", StringComparison.Ordinal)
        && name.EndsWith(".Domain", StringComparison.Ordinal);

    private static AuditRule Build(IReadOnlyEntityType readOnlyType)
    {
        var entityType = (IEntityType)readOnlyType;
        var clrType = entityType.ClrType;
        var skipped = AlwaysSkipped
            .Concat(entityType.GetProperties()
                .Where(p => p.PropertyInfo?.GetCustomAttribute<NotAuditedAttribute>() is not null)
                .Select(p => p.Name))
            .ToHashSet(StringComparer.Ordinal);

        if (!IsDomainEntity(clrType) && !typeof(IAuditable).IsAssignableFrom(clrType))
        {
            return new AuditRule(OutsideDomain, clrType.Name, null, skipped);
        }

        if (clrType.GetCustomAttribute<NotAuditedAttribute>() is { } notAudited)
        {
            return new AuditRule(notAudited.Reason, clrType.Name, null, skipped);
        }

        var (rootKey, problem) = ResolveRoot(entityType);
        return new AuditRule(null, rootKey?.PrincipalEntityType.ClrType.Name ?? clrType.Name, rootKey, skipped, problem);
    }

    private static (IForeignKey? Key, string? Problem) ResolveRoot(IEntityType entityType)
    {
        var clrType = entityType.ClrType;
        var keys = entityType.GetForeignKeys().Where(k => k.PrincipalEntityType != entityType).ToList();

        if (clrType.GetCustomAttribute<AuditRootAttribute>() is { } explicitRoot)
        {
            var toRoot = keys.Where(k => k.PrincipalEntityType.ClrType == explicitRoot.Root).ToList();
            return toRoot.Count == 1
                ? (toRoot[0], null)
                : (null, $"[AuditRoot({explicitRoot.Root.Name})] بلا علاقة واحدة إليه");
        }

        if (typeof(AggregateRoot).IsAssignableFrom(clrType))
        {
            return (null, null);
        }

        // الأب الذي يملكه: علاقة ملكية، أو مجموعة أبناء في الأب؛ وإلا علاقة إلزامية يُحذف بحذف أبيه
        var owning = keys.Where(k => k.IsOwnership || k.PrincipalToDependent is not null).ToList();
        if (owning.Count == 0)
        {
            owning = keys.Where(k => k is { IsRequired: true, DeleteBehavior: DeleteBehavior.Cascade }).ToList();
        }

        return owning.Count switch
        {
            0 => (null, null),
            1 => (owning[0], null),
            _ => (null, $"يتبع أكثر من كيان ({string.Join("، ", owning.Select(k => k.PrincipalEntityType.ClrType.Name))}): حدد جذره بـ [AuditRoot]"),
        };
    }
}
