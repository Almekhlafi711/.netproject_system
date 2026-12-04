using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Domain.Prospects;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Prospects;

public sealed record ProspectCounts(int Pending, int Approved, int Rejected);

public sealed record GetProspectCountsQuery : IQuery<ProspectCounts>;

internal sealed class GetProspectCountsHandler(ICustomersDbContext db) : IQueryHandler<GetProspectCountsQuery, ProspectCounts>
{
    public async Task<Result<ProspectCounts>> Handle(GetProspectCountsQuery query, CancellationToken cancellationToken)
    {
        var counts = await db.TargetCustomers.AsNoTracking()
            .GroupBy(p => p.Status)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        return new ProspectCounts(
            counts.GetValueOrDefault(ProspectStatus.Pending),
            counts.GetValueOrDefault(ProspectStatus.Approved),
            counts.GetValueOrDefault(ProspectStatus.Rejected));
    }
}
