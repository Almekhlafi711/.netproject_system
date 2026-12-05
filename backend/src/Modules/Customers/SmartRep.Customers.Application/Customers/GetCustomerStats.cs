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
        // «جديد هذا الشهر» من بدأ التعامل مع الشركة هذا الشهر (F3.14)، لا من وصل سجله: تاريخ الإنشاء والمزامنة لا يدخلان هنا،
        // ومن لا يُعرف بدء تعامله لا يُعدّ
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var nextMonth = monthStart.AddMonths(1);

        var rows = await db.Customers.AsNoTracking()
            .Select(c => new { c.Status, c.Segment, c.CurrentRepId, c.Latitude, c.CreditLimit, c.CustomerSince })
            .ToListAsync(cancellationToken);

        return new CustomerStats(
            rows.Count,
            rows.Count(r => r.Status == CustomerStatus.Active),
            rows.Count(r => r.Status == CustomerStatus.Suspended),
            rows.Count(r => r.CurrentRepId == null),
            rows.Count(r => r.Latitude == null),
            rows.Count(r => r.CustomerSince >= monthStart && r.CustomerSince < nextMonth),
            rows.Sum(r => r.CreditLimit),
            rows.GroupBy(r => r.Segment).Select(g => new SegmentCount(g.Key, g.Count())).OrderByDescending(s => s.Count).ToList());
    }
}
