using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Integration.Application.Sync;

public sealed record SyncRunView(
    Guid Id,
    string Feed,
    string SourceSystem,
    string TriggeredBy,
    string Status,
    DateTime StartedAtUtc,
    DateTime? FinishedAtUtc,
    DateTime? SinceUtc,
    DateTime? WatermarkAfterUtc,
    int Pages,
    int Fetched,
    int Created,
    int Updated,
    int Deactivated,
    int Unchanged,
    int Failed,
    string? Error);

/// <summary>سجل التشغيلات للشركة الحالية، الأحدث أولاً، ولمسار واحد إن حُدد.</summary>
public sealed record GetSyncRunsQuery(PageRequest Page, string? Feed) : IQuery<PagedResult<SyncRunView>>;

internal sealed class GetSyncRunsHandler(IIntegrationDbContext db, ICurrentUser user) : IQueryHandler<GetSyncRunsQuery, PagedResult<SyncRunView>>
{
    public async Task<Result<PagedResult<SyncRunView>>> Handle(GetSyncRunsQuery query, CancellationToken cancellationToken)
    {
        var companyId = user.Scope.CompanyId ?? Guid.Empty;
        var runs = db.SyncRuns.AsNoTracking().Where(r => r.CompanyId == companyId);
        if (!string.IsNullOrWhiteSpace(query.Feed))
        {
            runs = runs.Where(r => r.Feed == query.Feed);
        }

        var total = await runs.CountAsync(cancellationToken);
        var items = await runs
            .OrderByDescending(r => r.StartedAtUtc)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .Select(r => new SyncRunView(
                r.Id, r.Feed, r.SourceSystem, r.TriggeredBy, r.Status.ToString(), r.StartedAtUtc, r.FinishedAtUtc, r.SinceUtc, r.WatermarkAfterUtc,
                r.Pages, r.Fetched, r.Created, r.Updated, r.Deactivated, r.Unchanged, r.Failed, r.Error))
            .ToListAsync(cancellationToken);

        return new PagedResult<SyncRunView>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}
