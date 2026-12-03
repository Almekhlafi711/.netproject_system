using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Integration.Application.CompanySystems;

namespace SmartRep.Integration.Application.Sync;

/// <summary>
/// تعريف مسار مزامنة واحد: أي مورد من أي نظام، ونوع سجله، وترتيبه بين المسارات، وجدوله. يُعرَّف لكل نوع بيانات
/// مرة واحدة في <see cref="SyncFeedCatalog"/>، وتطبيقه تنفّذه الوحدة المالكة عبر <see cref="IReplicaApplier{TRecord}"/>.
/// </summary>
public abstract class SyncFeedDefinition
{
    protected SyncFeedDefinition(string name, string sourceSystem, string resource, int order, string cron, int pageSize)
    {
        Name = name;
        SourceSystem = sourceSystem;
        Resource = resource;
        Order = order;
        Cron = cron;
        PageSize = pageSize;
    }

    /// <summary>الاسم الثابت، مثل <c>crm.customers</c>: مفتاح الحالة والسجل والمهمة المجدولة.</summary>
    public string Name { get; }

    /// <summary>نظام الشركة المصدر.</summary>
    public string SourceSystem { get; }

    /// <summary>مسار المورد في عقد النظام، مثل <c>customers</c>.</summary>
    public string Resource { get; }

    /// <summary>ترتيب التشغيل عند مزامنة الكل: الفروع قبل الموظفين، والأصناف قبل الأسعار، والعملاء قبل الذمم.</summary>
    public int Order { get; }

    /// <summary>جدول التشغيل الآلي (Cron).</summary>
    public string Cron { get; }

    /// <summary>عدد السجلات في كل صفحة: كبير بما يكفي لقلة الطلبات، وصغير بما يكفي لدفعة حفظ سريعة.</summary>
    public int PageSize { get; }

    public abstract Type RecordType { get; }

    /// <summary>
    /// جلب صفحة من المصدر بنوع سجل هذا المسار، دون تطبيقها. به تقرأ المزامنة، واختبارات التوافق التي يجتازها كل محوّل.
    /// </summary>
    public abstract Task<ChangePage<ExternalRecord>> FetchPageAsync(ICompanySystemsClient client, ChangeQuery query, CancellationToken cancellationToken);

    /// <summary>جلب صفحة وتطبيقها بالوحدة المالكة. <paramref name="services"/> نطاق خدمات جديد لكل صفحة.</summary>
    internal abstract Task<FeedPage> RunPageAsync(
        IServiceProvider services, ICompanySystemsClient client, ChangeQuery query, ReplicaContext context, CancellationToken cancellationToken);
}

/// <summary>مسار مزامنة لنوع سجل محدد.</summary>
public sealed class SyncFeedDefinition<TRecord>(string name, string sourceSystem, string resource, int order, string cron, int pageSize = 500)
    : SyncFeedDefinition(name, sourceSystem, resource, order, cron, pageSize)
    where TRecord : ExternalRecord
{
    public override Type RecordType => typeof(TRecord);

    public override async Task<ChangePage<ExternalRecord>> FetchPageAsync(ICompanySystemsClient client, ChangeQuery query, CancellationToken cancellationToken)
    {
        var page = await client.GetChangesAsync<TRecord>(SourceSystem, Resource, query, cancellationToken);
        return new ChangePage<ExternalRecord>(page.Items, page.NextCursor);
    }

    internal override async Task<FeedPage> RunPageAsync(
        IServiceProvider services, ICompanySystemsClient client, ChangeQuery query, ReplicaContext context, CancellationToken cancellationToken)
    {
        var page = await client.GetChangesAsync<TRecord>(SourceSystem, Resource, query, cancellationToken);
        if (page.Items.Count == 0)
        {
            return new FeedPage(0, page.NextCursor, null, ReplicaApplyResult.Empty, []);
        }

        var result = await services.GetRequiredService<IReplicaApplier<TRecord>>().ApplyAsync(page.Items, context, cancellationToken);

        // وقت تعديل كل سجل فاشل: أساس عدم تجاوز نقطة المزامنة له (SyncWatermark.Next)
        var modifiedById = page.Items.GroupBy(r => r.ExternalId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Min(r => r.ModifiedAtUtc), StringComparer.Ordinal);
        var failures = result.Errors
            .Select(e => new FeedFailure(e.ExternalId, e.Reason, modifiedById.TryGetValue(e.ExternalId, out var at) ? at : page.Items.Min(r => r.ModifiedAtUtc)))
            .ToList();

        return new FeedPage(page.Items.Count, page.NextCursor, page.Items.Max(r => r.ModifiedAtUtc), result, failures);
    }
}

/// <summary>نتيجة صفحة واحدة.</summary>
internal sealed record FeedPage(int Fetched, string? NextCursor, DateTime? MaxModifiedUtc, ReplicaApplyResult Result, IReadOnlyList<FeedFailure> Failures)
{
    public DateTime? MinFailedModifiedUtc => Failures.Count == 0 ? null : Failures.Min(f => f.SourceModifiedAtUtc);
}

/// <summary>سجل فشل تطبيقه، بوقت تعديله في المصدر.</summary>
internal sealed record FeedFailure(string ExternalId, string Reason, DateTime SourceModifiedAtUtc);
