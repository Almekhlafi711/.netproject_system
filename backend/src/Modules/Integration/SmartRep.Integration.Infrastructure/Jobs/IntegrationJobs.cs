using Hangfire;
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

    [DisableConcurrentExecution(LockTimeoutSeconds)]
    [AutomaticRetry(Attempts = 0)]
    public Task DispatchOutboundAsync(CancellationToken cancellationToken) => dispatcher.DispatchDueAsync(cancellationToken);
}

/// <summary>التشغيل اليدوي في الخلفية عبر طابور Hangfire.</summary>
internal sealed class HangfireSyncScheduler(IBackgroundJobClient jobs) : ISyncJobScheduler
{
    public void Enqueue(Guid companyId, string? feed, string triggeredBy) =>
        jobs.Enqueue<IntegrationJobs>(j => j.RunForCompanyAsync(companyId, feed, triggeredBy, CancellationToken.None));
}
