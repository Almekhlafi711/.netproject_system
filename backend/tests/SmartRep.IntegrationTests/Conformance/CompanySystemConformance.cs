using SmartRep.Application.Abstractions.Integration;
using SmartRep.Integration.Application.CompanySystems;
using SmartRep.Integration.Application.Sync;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.IntegrationTests.Conformance;

/// <summary>المسارات التي يجتازها كل هدف: كل ما في الكتالوج، فمسار جديد يدخل الاختبارات تلقائياً.</summary>
public static class ConformanceFeeds
{
    public static TheoryData<string> All => new(SyncFeedCatalog.All.Select(f => f.Name));
}

/// <summary>
/// اختبارات التوافق مع عقد التكامل v1 (F0.7): ما يجب أن يصح في أي محوّل مع نظامه قبل أن يُختار في الإعداد. تُجرى على
/// المنفذ كما تبنيه المنصة (الموجّه ← المحوّل المختار ← النظام)، لكل مسار في <see cref="SyncFeedCatalog"/>:
///  - الفحص: النظام المضبوط متاح، وغير المضبوط يظهر كذلك.
///  - القراءة كاملة صفحةً صفحة: كل سجل مرة واحدة، بالترتيب الذي يلزمه العقد، والأوقات UTC.
///  - <c>changedSince</c>: لا يعيد إلا ما عُدِّل بعده.
///  - السجل المعطّل يصل <c>isActive=false</c> ولا يختفي.
///  - المفتاح الخاطئ: يفشل الجلب باستثناء المنصة، ويظهر النظام غير متاح.
/// والإرسال (مفتاح منع التكرار والرفض النهائي) يُضاف هنا مع أول مورد إرسال في العقد (طلب العميل، سبرنت 3).
/// </summary>
public abstract class CompanySystemConformance<TTarget>(TTarget target) : IClassFixture<TTarget>
    where TTarget : ConformanceTarget
{
    private const int MaxPages = 1000;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ConfiguredSystems_AreReachable()
    {
        var configured = SourceSystems.All.Where(target.Client.IsConfigured).ToList();

        Assert.Contains(SyncFeedCatalog.All[0].SourceSystem, configured);
        foreach (var system in configured)
        {
            var health = await target.Client.CheckAsync(system, Cancellation);
            Assert.True(health is { Configured: true, Reachable: true }, $"{system}: {health.Error}");
        }
    }

    [Fact]
    public async Task UnconfiguredSystem_IsReportedAsSuch()
    {
        Assert.False(target.Client.IsConfigured(target.UnconfiguredSystem));

        var health = await target.Client.CheckAsync(target.UnconfiguredSystem, Cancellation);

        Assert.False(health.Configured);
        Assert.False(health.Reachable);
    }

    [Theory]
    [MemberData(nameof(ConformanceFeeds.All), MemberType = typeof(ConformanceFeeds))]
    public async Task FullRead_InPagesOfOne_ReturnsEveryRecordOnce_InContractOrder(string feedName)
    {
        var feed = Feed(feedName);

        var all = await ReadAllAsync(feed, since: null, limit: 1000);
        var paged = await ReadAllAsync(feed, since: null, limit: 1);

        Assert.True(all.Count > 0, $"{feed.Name}: لا سجلات في الهدف؛ الاختبار يحتاج بيانات.");
        Assert.Equal(all.Select(r => r.ExternalId), paged.Select(r => r.ExternalId));
        Assert.Equal(all.Count, all.Select(r => r.ExternalId).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(
            all.OrderBy(r => r.ModifiedAtUtc).ThenBy(r => r.ExternalId, StringComparer.Ordinal).Select(r => r.ExternalId),
            all.Select(r => r.ExternalId));
        Assert.All(all, r =>
        {
            Assert.False(string.IsNullOrWhiteSpace(r.ExternalId));
            Assert.Equal(DateTimeKind.Utc, r.ModifiedAtUtc.Kind);
        });
    }

    [Theory]
    [MemberData(nameof(ConformanceFeeds.All), MemberType = typeof(ConformanceFeeds))]
    public async Task ChangedSince_ReturnsOnlyWhatChangedAfterIt(string feedName)
    {
        var feed = Feed(feedName);
        var watermark = (await ReadAllAsync(feed, since: null, limit: 1000)).Max(r => r.ModifiedAtUtc);
        Assert.Empty(await ReadAllAsync(feed, watermark, limit: 1000));

        var changedId = await Hooks(feed).Change(Cancellation);
        var changed = await ReadAllAsync(feed, watermark, limit: 1000);

        var record = Assert.Single(changed);
        Assert.Equal(changedId, record.ExternalId);
        Assert.True(record.ModifiedAtUtc > watermark);
    }

    [Theory]
    [MemberData(nameof(ConformanceFeeds.All), MemberType = typeof(ConformanceFeeds))]
    public async Task Deactivation_ArrivesAsInactive_AndTheRecordIsKept(string feedName)
    {
        var feed = Feed(feedName);
        if (Hooks(feed).Deactivate is not { } deactivate)
        {
            Assert.Skip($"{feed.Name}: الهدف لا يعطّل هذا النوع (سجل واحد).");
            return;
        }

        var watermark = (await ReadAllAsync(feed, since: null, limit: 1000)).Max(r => r.ModifiedAtUtc);
        var id = await deactivate(Cancellation);

        var changed = Assert.Single(await ReadAllAsync(feed, watermark, limit: 1000));
        Assert.Equal(id, changed.ExternalId);
        Assert.False(changed.IsActive);
        Assert.Contains(await ReadAllAsync(feed, since: null, limit: 1000), r => r.ExternalId == id && !r.IsActive);
    }

    [Fact]
    public async Task WrongCredentials_FailTheFetch_AndTheSystemShowsUnreachable()
    {
        var feed = SyncFeedCatalog.All[0];

        await Assert.ThrowsAsync<CompanySystemException>(() =>
            feed.FetchPageAsync(target.ClientWithWrongCredentials, new ChangeQuery(null, null, 1), Cancellation));
        var health = await target.ClientWithWrongCredentials.CheckAsync(feed.SourceSystem, Cancellation);

        Assert.True(health.Configured);
        Assert.False(health.Reachable);
    }

    private static SyncFeedDefinition Feed(string name) => SyncFeedCatalog.All.Single(f => f.Name == name);

    private FeedHooks Hooks(SyncFeedDefinition feed) =>
        target.Feeds.TryGetValue(feed.Name, out var hooks)
            ? hooks
            : throw new InvalidOperationException($"الهدف {typeof(TTarget).Name} لا يحاكي تعديلات المسار {feed.Name}؛ أضفه إلى Feeds فيه.");

    /// <summary>كل الصفحات حتى آخرها (<c>nextCursor</c> فارغ)، مع التحقق من حد الصفحة.</summary>
    private async Task<List<ExternalRecord>> ReadAllAsync(SyncFeedDefinition feed, DateTime? since, int limit)
    {
        var records = new List<ExternalRecord>();
        string? cursor = null;
        for (var pages = 0; pages < MaxPages; pages++)
        {
            var page = await feed.FetchPageAsync(target.Client, new ChangeQuery(since, cursor, limit), Cancellation);
            Assert.True(page.Items.Count <= limit, $"{feed.Name}: صفحة بـ {page.Items.Count} سجلاً والحد {limit}.");
            records.AddRange(page.Items);
            if (page.NextCursor is null)
            {
                return records;
            }

            cursor = page.NextCursor;
        }

        throw new InvalidOperationException($"{feed.Name}: لم تنتهِ الصفحات بعد {MaxPages} صفحة (nextCursor لا يفرغ).");
    }
}
