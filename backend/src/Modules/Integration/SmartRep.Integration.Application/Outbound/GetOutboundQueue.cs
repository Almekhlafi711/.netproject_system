using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.Integration.Domain.Outbound;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Integration.Application.Outbound;

public sealed record OutboundDocumentView(
    Guid Id,
    string TargetSystem,
    string DocumentType,
    Guid DocumentId,
    string DocumentNumber,
    string Status,
    int Attempts,
    DateTime CreatedAtUtc,
    DateTime NextAttemptAtUtc,
    DateTime? LastAttemptAtUtc,
    DateTime? AcceptedAtUtc,
    string? ExternalReference,
    string? LastError);

/// <summary>أعداد الطابور بحسب الحالة: ما ينتظر، وما قُبل، وما يحتاج تدخلاً.</summary>
public sealed record OutboundCounts(int Pending, int Accepted, int Rejected, int Failed);

public sealed record OutboundQueueView(OutboundCounts Counts, PagedResult<OutboundDocumentView> Documents);

/// <summary>طابور الإرسال للشركة الحالية، بحالة محددة إن طُلبت، الأحدث أولاً.</summary>
public sealed record GetOutboundQueueQuery(PageRequest Page, OutboundStatus? Status) : IQuery<OutboundQueueView>;

internal sealed class GetOutboundQueueHandler(IIntegrationDbContext db, ICurrentUser user) : IQueryHandler<GetOutboundQueueQuery, OutboundQueueView>
{
    public async Task<Result<OutboundQueueView>> Handle(GetOutboundQueueQuery query, CancellationToken cancellationToken)
    {
        var companyId = user.Scope.CompanyId ?? Guid.Empty;
        var all = db.OutboundDocuments.AsNoTracking().Where(d => d.CompanyId == companyId);

        var byStatus = await all.GroupBy(d => d.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
        int Count(OutboundStatus status) => byStatus.FirstOrDefault(s => s.Key == status)?.Count ?? 0;
        var counts = new OutboundCounts(Count(OutboundStatus.Pending), Count(OutboundStatus.Accepted), Count(OutboundStatus.Rejected), Count(OutboundStatus.Failed));

        var documents = query.Status is { } status ? all.Where(d => d.Status == status) : all;
        var total = await documents.CountAsync(cancellationToken);
        var items = await documents
            .OrderByDescending(d => d.CreatedAtUtc)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .Select(d => new OutboundDocumentView(
                d.Id, d.TargetSystem, d.DocumentType, d.DocumentId, d.DocumentNumber, d.Status.ToString(), d.Attempts, d.CreatedAtUtc,
                d.NextAttemptAtUtc, d.LastAttemptAtUtc, d.AcceptedAtUtc, d.ExternalReference, d.LastError))
            .ToListAsync(cancellationToken);

        return new OutboundQueueView(counts, new PagedResult<OutboundDocumentView>(items, query.Page.SafePage, query.Page.SafePageSize, total));
    }
}
