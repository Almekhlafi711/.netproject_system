using System.Collections.Concurrent;
using System.Globalization;
using Hangfire;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Integration.Application.CompanySystems;
using SmartRep.Integration.Application.Sync;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.IntegrationTests.Infrastructure;

/// <summary>سجل اختبار بصيغة عقد التكامل. <see cref="Invalid"/> يجعل التطبيق يرفضه (كعميل يشير إلى فرع لم يُزامَن).</summary>
public sealed record TestItem : ExternalRecord
{
    public required string Name { get; init; }

    public bool Invalid { get; init; }
}

/// <summary>
/// خادم مستقل على قاعدة الاختبار نفسها، فيه محوّل أنظمة شركة وهمي ومنفّذ نسخ في الذاكرة ومسارات اختبار، ليُختبر محرك
/// المزامنة والإرسال على قاعدة حقيقية دون أي نظام خارجي. يُبنى مرة واحدة للمجموعة.
/// </summary>
public sealed class CompanySystemsHarness
{
    public static readonly string[] Feeds = ["test.full", "test.overlap", "test.failure", "test.outage"];

    private static readonly Lock Gate = new();
    private static CompanySystemsHarness? _instance;

    private CompanySystemsHarness(SmartRepApiFactory factory)
    {
        Host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            // لا يعالج مهام Hangfire: طابورها في القاعدة مشترك مع الخادم الأساسي، ومساراته وعميله هنا وهميان، فلو التقط
            // مهمة من مهام الخادم الأساسي (المزامنة الأولى عند البدء، أو تشغيلاً يدوياً) لشغّلها بمسارات الاختبار
            var hangfireServer = services
                .Where(d => d.ServiceType == typeof(IHostedService) && d.ImplementationFactory?.Method.ReturnType == typeof(BackgroundJobServerHostedService))
                .ToList();
            hangfireServer.Count.ShouldBe(1, "خادم Hangfire لم يُعثر على تسجيله ليُزال من خادم المحاكاة");
            services.Remove(hangfireServer[0]);

            services.AddSingleton<ICompanySystemsClient>(Client);
            services.AddSingleton<IReplicaApplier<TestItem>>(Applier);
            foreach (var feed in Feeds)
            {
                services.AddSingleton<SyncFeedDefinition>(new SyncFeedDefinition<TestItem>(feed, SourceSystems.Inventory, feed, 1, "0 0 1 1 *", pageSize: 2));
            }
        }));
    }

    public FakeCompanySystemsClient Client { get; } = new();

    public InMemoryReplica Applier { get; } = new();

    public WebApplicationFactory<Program> Host { get; }

    public static CompanySystemsHarness For(SmartRepApiFactory factory)
    {
        lock (Gate)
        {
            return _instance ??= new CompanySystemsHarness(factory);
        }
    }
}

/// <summary>
/// نظام شركة وهمي يلتزم بعقد v1: يرتب بوقت التعديل ثم المعرّف، ويرقّم بمؤشر، ويحترم changedSince. يمكن جعله «منقطعاً»،
/// وتحديد نتيجة إرسال كل مستند.
/// </summary>
public sealed class FakeCompanySystemsClient : ICompanySystemsClient
{
    private readonly ConcurrentDictionary<string, List<TestItem>> _resources = new(StringComparer.Ordinal);

    public ConcurrentQueue<(string Resource, ChangeQuery Query)> Queries { get; } = new();

    public ConcurrentQueue<(string System, string Path, Guid Key, string Payload)> Sent { get; } = new();

    private volatile bool _unavailable;

    /// <summary>محاكاة انقطاع نظام الشركة: كل جلب يرمي استثناء تعذر الوصول.</summary>
    public bool Unavailable
    {
        get => _unavailable;
        set => _unavailable = value;
    }

    public Func<Guid, SendOutcome> SendBehaviour { get; set; } = key => SendOutcome.Accepted("REF-" + key.ToString("N")[..8]);

    public void SetRecords(string resource, params TestItem[] items) => _resources[resource] = [.. items];

    public bool IsConfigured(string system) => true;

    public Task<ChangePage<TRecord>> GetChangesAsync<TRecord>(string system, string resource, ChangeQuery query, CancellationToken cancellationToken)
        where TRecord : ExternalRecord
    {
        if (Unavailable)
        {
            throw new CompanySystemException(system, "محاكاة انقطاع نظام الشركة");
        }

        Queries.Enqueue((resource, query));
        var ordered = (_resources.GetValueOrDefault(resource) ?? [])
            .Where(r => query.SinceUtc is null || r.ModifiedAtUtc > query.SinceUtc)
            .OrderBy(r => r.ModifiedAtUtc).ThenBy(r => r.ExternalId, StringComparer.Ordinal)
            .ToList();
        var offset = query.Cursor is null ? 0 : int.Parse(query.Cursor, CultureInfo.InvariantCulture);
        var items = ordered.Skip(offset).Take(query.Limit).Cast<TRecord>().ToList();
        var next = offset + query.Limit < ordered.Count ? (offset + query.Limit).ToString(CultureInfo.InvariantCulture) : null;
        return Task.FromResult(new ChangePage<TRecord>(items, next));
    }

    public Task<SendOutcome> SendAsync(string system, string path, Guid idempotencyKey, string payloadJson, CancellationToken cancellationToken)
    {
        Sent.Enqueue((system, path, idempotencyKey, payloadJson));
        return Task.FromResult(SendBehaviour(idempotencyKey));
    }

    public Task<SystemHealth> CheckAsync(string system, CancellationToken cancellationToken) =>
        Task.FromResult(new SystemHealth(system, true, true, 1, null));
}

/// <summary>منفّذ نسخ في الذاكرة يطبّق قواعد المنفذ: التحديث بالمعرّف، وتجاهل النسخة غير الأحدث، والتعطيل، ورفض المخالف.</summary>
public sealed class InMemoryReplica : IReplicaApplier<TestItem>
{
    public ConcurrentDictionary<string, TestItem> Store { get; } = new(StringComparer.Ordinal);

    public Task<ReplicaApplyResult> ApplyAsync(IReadOnlyList<TestItem> records, ReplicaContext context, CancellationToken cancellationToken)
    {
        var tally = new ReplicaTally();
        foreach (var record in records)
        {
            if (record.Invalid)
            {
                tally.RecordError(record.ExternalId, "السجل يشير إلى مرجع غير موجود بعد");
            }
            else if (!Store.TryGetValue(record.ExternalId, out var existing))
            {
                Store[record.ExternalId] = record;
                tally.RecordCreated();
            }
            else if (!ExternalOwnership.IsNewer(existing.ModifiedAtUtc, record.ModifiedAtUtc))
            {
                tally.RecordUnchanged();
            }
            else
            {
                Store[record.ExternalId] = record;
                if (record.IsActive)
                {
                    tally.RecordUpdated();
                }
                else
                {
                    tally.RecordDeactivated();
                }
            }
        }

        return Task.FromResult(tally.ToResult());
    }
}
