using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Integration.Application.Sync;

public sealed record SyncRecordErrorView(Guid Id, Guid RunId, string Feed, string ExternalId, string Reason, DateTime SourceModifiedAtUtc, DateTime OccurredAtUtc);

/// <summary>السجلات المرفوضة للشركة الحالية، الأحدث أولاً، لتشغيل أو مسار محدد إن طُلب.</summary>
public sealed record GetSyncRecordErrorsQuery(PageRequest Page, string? Feed, Guid? RunId) : IQuery<PagedResult<SyncRecordErrorView>>;

internal sealed class GetSyncRecordErrorsHandler(IIntegrationDbContext db, ICurrentUser user)
    : IQueryHandler<GetSyncRecordErrorsQuery, PagedResult<SyncRecordErrorView>>
{
    public async Task<Result<PagedResult<SyncRecordErrorView>>> Handle(GetSyncRecordErrorsQuery query, CancellationToken cancellationToken)
    {
        var companyId = user.Scope.CompanyId ?? Guid.Empty;
        var errors = db.SyncRecordErrors.AsNoTracking().Where(e => e.CompanyId == companyId);
        if (!string.IsNullOrWhiteSpace(query.Feed))
        {
            errors = errors.Where(e => e.Feed == query.Feed);
        }

        if (query.RunId is { } runId)
        {
            errors = errors.Where(e => e.RunId == runId);
        }

        var total = await errors.CountAsync(cancellationToken);
        var items = await errors
            .OrderByDescending(e => e.OccurredAtUtc)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .Select(e => new SyncRecordErrorView(e.Id, e.RunId, e.Feed, e.ExternalId, e.Reason, e.SourceModifiedAtUtc, e.OccurredAtUtc))
            .ToListAsync(cancellationToken);

        return new PagedResult<SyncRecordErrorView>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}
