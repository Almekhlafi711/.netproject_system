using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Domain.Customers;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Customers;

public sealed record SegmentCount(CustomerSegment Segment, int Count);

public sealed record CustomerStats(
    int Total, int Active, int Suspended, int Unassigned, int WithoutLocation, int NewThisMonth,
    decimal TotalCreditLimit, IReadOnlyList<SegmentCount> BySegment);

/// <summary>مؤشرات العملاء ضمن نطاق المستخدم.</summary>
public sealed record GetCustomerStatsQuery : IQuery<CustomerStats>;

internal sealed class GetCustomerStatsHandler(ICustomersDbContext db, TimeProvider time) : IQueryHandler<GetCustomerStatsQuery, CustomerStats>
{
    public async Task<Result<CustomerStats>> Handle(GetCustomerStatsQuery query, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        var rows = await db.Customers.AsNoTracking()
            .Select(c => new { c.Status, c.Segment, c.CurrentRepId, c.Latitude, c.CreditLimit, c.CreatedAtUtc })
            .ToListAsync(cancellationToken);

        return new CustomerStats(
            rows.Count,
            rows.Count(r => r.Status == CustomerStatus.Active),
            rows.Count(r => r.Status == CustomerStatus.Suspended),
            rows.Count(r => r.CurrentRepId == null),
            rows.Count(r => r.Latitude == null),
            rows.Count(r => r.CreatedAtUtc >= monthStart),
            rows.Sum(r => r.CreditLimit),
            rows.GroupBy(r => r.Segment).Select(g => new SegmentCount(g.Key, g.Count())).OrderByDescending(s => s.Count).ToList());
    }
}
