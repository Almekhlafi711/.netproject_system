using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartRep.Application.Abstractions.Auditing;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.Integration.Application.CompanySystems;
using SmartRep.Integration.Domain.Sync;

namespace SmartRep.Integration.Application.Sync;

/// <summary>
/// منسّق المزامنة الواردة: يشغّل مسار مزامنة لكل شركة، صفحة صفحة، ويسجل كل تشغيل بأعداده.
///
/// ضمانات الدقة:
///  - نقطة المزامنة لا تتقدم إلا بعد نجاح التطبيق، ولا تتجاوز أقدم سجل فشل (<see cref="SyncWatermark.Next"/>).
///  - كل تشغيل يعيد قراءة نافذة تداخل، والتطبيق آمن للتكرار، فلا يفوت سجل تأخر حفظه في المصدر.
///  - فشل الاتصال يُسجَّل ولا يغيّر شيئاً، والتشغيل التالي يكمل من النقطة نفسها.
/// ضمانات الأداء:
///  - كل صفحة في نطاق خدمات جديد، فلا تتراكم الكيانات في الذاكرة مع المزامنات الكبيرة.
///  - حد أقصى للصفحات في التشغيل الواحد؛ ما بقي يكمله التشغيل التالي من النقطة التي وصلها هذا.
/// </summary>
public sealed partial class SyncOrchestrator(
    IIntegrationDbContext db,
    IEnumerable<SyncFeedDefinition> feeds,
    ICompanySystemsClient client,
    IServiceScopeFactory scopes,
    IOrganizationDirectory organization,
    TimeProvider time,
    ILogger<SyncOrchestrator> logger)
{
    public const int MaxPagesPerRun = 2000;

    private readonly IReadOnlyList<SyncFeedDefinition> _feeds = feeds.OrderBy(f => f.Order).ThenBy(f => f.Name, StringComparer.Ordinal).ToList();

    /// <summary>المسارات المعرّفة بترتيب اعتمادياتها.</summary>
    public IReadOnlyList<SyncFeedDefinition> Feeds => _feeds;

    public SyncFeedDefinition? Find(string feedName) => _feeds.FirstOrDefault(f => string.Equals(f.Name, feedName, StringComparison.Ordinal));

    /// <summary>تشغيل مسار لكل الشركات (المهمة المجدولة والتشغيل اليدوي).</summary>
    public async Task RunFeedAsync(string feedName, string triggeredBy, CancellationToken cancellationToken)
    {
        var feed = Find(feedName);
        if (feed is null)
        {
            LogUnknownFeed(logger, feedName);
            return;
        }

        foreach (var companyId in await organization.GetCompanyIdsAsync(cancellationToken))
        {
            await RunAsync(companyId, feed, triggeredBy, cancellationToken);
        }
    }

    /// <summary>مزامنة كل المسارات بالترتيب (أول ربط أو بعد انقطاع طويل): الفروع قبل الموظفين، والأصناف قبل الأسعار...</summary>
    public async Task RunAllAsync(string triggeredBy, CancellationToken cancellationToken)
    {
        foreach (var feed in _feeds)
        {
            await RunFeedAsync(feed.Name, triggeredBy, cancellationToken);
        }
    }

    /// <summary>
    /// المزامنة الأولى (F1.9b): كل مسار لم ينجح قط لشركة يعمل لها بترتيب الاعتماديات، فلا ينتظر التثبيت الجديد موعد الليل
    /// ولا مستخدماً يملك إدارة التكامل. ما نجح مرة لا يُعاد هنا (يكمله موعده)، فلا شيء يعمل على قاعدة سبقت مزامنتها؛
    /// وما فشل يبقى «لم ينجح قط» فيُعاد في المرة التالية.
    /// </summary>
    public async Task RunNeverSucceededAsync(string triggeredBy, CancellationToken cancellationToken)
    {
        var succeeded = (await db.SyncStates.AsNoTracking()
                .Where(s => s.LastSuccessAtUtc != null)
                .Select(s => new { s.CompanyId, s.Feed })
                .ToListAsync(cancellationToken))
            .Select(s => (s.CompanyId, s.Feed))
            .ToHashSet();

        foreach (var companyId in await organization.GetCompanyIdsAsync(cancellationToken))
        {
            foreach (var feed in _feeds.Where(f => !succeeded.Contains((companyId, f.Name))))
            {
                await RunAsync(companyId, feed, triggeredBy, cancellationToken);
            }
        }
    }

    /// <summary>التشغيل اليدوي لمسار واحد (أو للكل بالترتيب إن لم يُحدد) لشركة المستخدم وحدها.</summary>
    public async Task RunForCompanyAsync(Guid companyId, string? feedName, string triggeredBy, CancellationToken cancellationToken)
    {
        var selected = feedName is null ? _feeds : _feeds.Where(f => string.Equals(f.Name, feedName, StringComparison.Ordinal)).ToList();
        foreach (var feed in selected)
        {
            await RunAsync(companyId, feed, triggeredBy, cancellationToken);
        }
    }

    /// <summary>تشغيل مسار لشركة واحدة. يعيد سجل التشغيل، أو null إن كان النظام غير مضبوط أو المسار معطّلاً.</summary>
    public async Task<SyncRun?> RunAsync(Guid companyId, SyncFeedDefinition feed, string triggeredBy, CancellationToken cancellationToken)
    {
        if (!client.IsConfigured(feed.SourceSystem))
        {
            LogNotConfigured(logger, feed.Name, feed.SourceSystem);
            return null;
        }

        var state = await db.SyncStates.FirstOrDefaultAsync(s => s.CompanyId == companyId && s.Feed == feed.Name, cancellationToken);
        if (state is null)
        {
            state = SyncState.Create(companyId, feed.Name, feed.SourceSystem);
            db.SyncStates.Add(state);
        }

        if (!state.IsEnabled)
        {
            return null;
        }

        var since = SyncWatermark.Since(state.WatermarkUtc);
        var run = SyncRun.Start(companyId, feed.Name, feed.SourceSystem, triggeredBy, since, time.GetUtcNow().UtcDateTime);
        db.SyncRuns.Add(run);
        state.RecordStarted(run.Id, run.StartedAtUtc);
        await db.SaveChangesAsync(cancellationToken);

        DateTime? maxModified = null;
        DateTime? minFailed = null;
        try
        {
            string? cursor = null;
            do
            {
                await using var scope = scopes.CreateAsyncScope();

                // ما يكتبه الـ ERP يُنسب إلى المزامنة لا إلى من شغّلها (F3.12): في سجل التدقيق وفي «عدّله»
                scope.ServiceProvider.GetRequiredService<AuditActor>().ActAs(AuditActor.ErpSync);
                var context = new ReplicaContext(companyId, feed.SourceSystem, time.GetUtcNow().UtcDateTime, state.BulkLoadThrough);
                var page = await feed.RunPageAsync(scope.ServiceProvider, client, new ChangeQuery(since, cursor, feed.PageSize), context, cancellationToken);

                var result = page.Result;
                run.AddPage(page.Fetched, result.Created, result.Updated, result.Deactivated, result.Unchanged, page.Failures.Count);
                foreach (var failure in page.Failures)
                {
                    db.SyncRecordErrors.Add(SyncRecordError.Create(
                        run.Id, companyId, feed.Name, failure.ExternalId, failure.Reason, failure.SourceModifiedAtUtc, context.NowUtc));
                }

                maxModified = Later(maxModified, page.MaxModifiedUtc);
                minFailed = Earlier(minFailed, page.MinFailedModifiedUtc);
                cursor = page.NextCursor;
                await db.SaveChangesAsync(cancellationToken);
            }
            while (cursor is not null && run.Pages < MaxPagesPerRun);

            var watermark = SyncWatermark.Next(state.WatermarkUtc, maxModified, minFailed);
            var now = time.GetUtcNow().UtcDateTime;
            run.Complete(watermark, now);
            state.RecordCompleted(watermark, maxModified, run.Failed > 0, now);
            await db.SaveChangesAsync(cancellationToken);
            LogCompleted(logger, feed.Name, companyId, run.Fetched, run.Created, run.Updated, run.Deactivated, run.Failed);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // أي فشل (اتصال، بيانات، قاعدة) يُسجَّل في التشغيل والحالة ولا يُسقط المهمة؛ النقطة لا تتقدم
        catch (Exception ex)
#pragma warning restore CA1031
        {
            run.Fail(ex.GetBaseException().Message, time.GetUtcNow().UtcDateTime);
            state.RecordFailed(ex.GetBaseException().Message);
            await db.SaveChangesAsync(CancellationToken.None);
            LogFailed(logger, feed.Name, companyId, ex);
        }

        return run;
    }

    private static DateTime? Later(DateTime? a, DateTime? b) => a is null ? b : b is null ? a : a > b ? a : b;

    private static DateTime? Earlier(DateTime? a, DateTime? b) => a is null ? b : b is null ? a : a < b ? a : b;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sync feed {Feed} is not defined")]
    private static partial void LogUnknownFeed(ILogger logger, string feed);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Sync feed {Feed} skipped: company system {System} is not configured")]
    private static partial void LogNotConfigured(ILogger logger, string feed, string system);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Sync {Feed} for company {CompanyId}: fetched {Fetched}, created {Created}, updated {Updated}, deactivated {Deactivated}, failed {Failed}")]
    private static partial void LogCompleted(ILogger logger, string feed, Guid companyId, int fetched, int created, int updated, int deactivated, int failed);

    [LoggerMessage(Level = LogLevel.Error, Message = "Sync {Feed} for company {CompanyId} failed")]
    private static partial void LogFailed(ILogger logger, string feed, Guid companyId, Exception exception);
}
