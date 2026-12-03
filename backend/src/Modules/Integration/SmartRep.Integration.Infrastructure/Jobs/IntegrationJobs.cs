using Hangfire;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartRep.Integration.Application.Outbound;
using SmartRep.Integration.Application.Sync;

namespace SmartRep.Integration.Infrastructure.Jobs;

/// <summary>
/// مهام التكامل في Hangfire. كل مهمة لا تعمل منها إلا نسخة واحدة في الوقت نفسه (حتى مع أكثر من خادم)، فلا تتسابق
/// مزامنتان على المسار نفسه ولا يرسل مرسِلان المستند نفسه. ولا إعادة تلقائية من Hangfire: المنسّق والمرسِل يسجلان
/// الفشل بأنفسهما ويكملان في الموعد التالي من النقطة الصحيحة.
/// </summary>
public sealed class IntegrationJobs(SyncOrchestrator orchestrator, OutboundDispatcher dispatcher)
{
    private const int LockTimeoutSeconds = 60 * 30;

    [DisableConcurrentExecution(LockTimeoutSeconds)]
    [AutomaticRetry(Attempts = 0)]
    public Task RunFeedAsync(string feed, CancellationToken cancellationToken) =>
        orchestrator.RunFeedAsync(feed, "المجدول", cancellationToken);

    [DisableConcurrentExecution(LockTimeoutSeconds)]
    [AutomaticRetry(Attempts = 0)]
    public Task RunForCompanyAsync(Guid companyId, string? feed, string triggeredBy, CancellationToken cancellationToken) =>
        orchestrator.RunForCompanyAsync(companyId, feed, triggeredBy, cancellationToken);

    /// <summary>وسم تشغيلات المزامنة الأولى في سجل المزامنة.</summary>
    public const string FirstSyncTrigger = "بدء الخادم";

    [DisableConcurrentExecution(LockTimeoutSeconds)]
    [AutomaticRetry(Attempts = 0)]
    public Task RunFirstSyncAsync(CancellationToken cancellationToken) =>
        orchestrator.RunNeverSucceededAsync(FirstSyncTrigger, cancellationToken);

    [DisableConcurrentExecution(LockTimeoutSeconds)]
    [AutomaticRetry(Attempts = 0)]
    public Task DispatchOutboundAsync(CancellationToken cancellationToken) => dispatcher.DispatchDueAsync(cancellationToken);
}

/// <summary>
/// المزامنة الأولى عند بدء الخادم (F1.9b): تضع في طابور Hangfire مهمة تشغّل كل مسار لم ينجح قط. بدء الخادم لا ينتظرها،
/// وتعطل الـ ERP يُسجَّل في تشغيلاتها كأي موعد، وعلى قاعدة سبقت مزامنتها لا تشغّل شيئاً. والقفل على المهمة يمنع خادمين
/// بدآ معاً من تكرارها في الوقت نفسه.
/// </summary>
internal sealed partial class FirstSyncOnStartup(IBackgroundJobClient jobs, ILogger<FirstSyncOnStartup> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            jobs.Enqueue<IntegrationJobs>(j => j.RunFirstSyncAsync(CancellationToken.None));
        }
#pragma warning disable CA1031 // تعذر وضعها في الطابور لا يوقف الخادم: المواعيد والتشغيل اليدوي باقية
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogNotQueued(logger, ex);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning, Message = "First sync on startup could not be queued; scheduled and manual syncs are unaffected")]
    private static partial void LogNotQueued(ILogger logger, Exception exception);
}

/// <summary>التشغيل اليدوي في الخلفية عبر طابور Hangfire.</summary>
internal sealed class HangfireSyncScheduler(IBackgroundJobClient jobs) : ISyncJobScheduler
{
    public void Enqueue(Guid companyId, string? feed, string triggeredBy) =>
        jobs.Enqueue<IntegrationJobs>(j => j.RunForCompanyAsync(companyId, feed, triggeredBy, CancellationToken.None));
}
