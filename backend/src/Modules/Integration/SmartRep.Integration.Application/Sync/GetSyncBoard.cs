using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.Integration.Application.CompanySystems;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Integration.Application.Sync;

/// <summary>حالة مسار مزامنة واحد للشركة الحالية.</summary>
public sealed record SyncFeedStatus(
    string Feed,
    string SourceSystem,
    string Resource,
    int Order,
    string Schedule,
    bool SystemConfigured,
    bool IsEnabled,
    DateTime? WatermarkUtc,
    DateTime? LastRunAtUtc,
    DateTime? LastSuccessAtUtc,
    string? LastStatus,
    string? LastError,
    int ConsecutiveFailures);

/// <summary>كل المسارات المعرّفة، بما فيها ما لم يعمل بعد، بترتيب اعتمادياتها.</summary>
public sealed record GetSyncBoardQuery : IQuery<IReadOnlyList<SyncFeedStatus>>;

internal sealed class GetSyncBoardHandler(IIntegrationDbContext db, SyncOrchestrator orchestrator, ICompanySystemsClient client, ICurrentUser user)
    : IQueryHandler<GetSyncBoardQuery, IReadOnlyList<SyncFeedStatus>>
{
    public async Task<Result<IReadOnlyList<SyncFeedStatus>>> Handle(GetSyncBoardQuery query, CancellationToken cancellationToken)
    {
        var companyId = user.Scope.CompanyId ?? Guid.Empty;
        var states = await db.SyncStates.AsNoTracking()
            .Where(s => s.CompanyId == companyId)
            .ToDictionaryAsync(s => s.Feed, StringComparer.Ordinal, cancellationToken);

        return orchestrator.Feeds.Select(f =>
        {
            states.TryGetValue(f.Name, out var s);
            return new SyncFeedStatus(
                f.Name, f.SourceSystem, f.Resource, f.Order, f.Cron, client.IsConfigured(f.SourceSystem), s?.IsEnabled ?? true,
                s?.WatermarkUtc, s?.LastRunAtUtc, s?.LastSuccessAtUtc, s?.LastStatus?.ToString(), s?.LastError, s?.ConsecutiveFailures ?? 0);
        }).ToList();
    }
}
