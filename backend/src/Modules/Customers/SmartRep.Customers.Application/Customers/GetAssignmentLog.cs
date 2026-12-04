using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Domain.Customers;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Customers;

public sealed record AssignmentLogItem(
    Guid CustomerId, string CustomerCode, string CustomerName, string RepName, string? PreviousRepName,
    DateOnly ValidFrom, DebtResponsibility? DebtResponsibility, string? Reason, string AssignedByName, DateTime AssignedAtUtc);

/// <summary>سجل التحويلات والإسنادات الأخير عبر كل العملاء ضمن النطاق.</summary>
public sealed record GetAssignmentLogQuery(PageRequest Page, Guid? RepId) : IQuery<PagedResult<AssignmentLogItem>>;

internal sealed class GetAssignmentLogHandler(ICustomersDbContext db) : IQueryHandler<GetAssignmentLogQuery, PagedResult<AssignmentLogItem>>
{
    public async Task<Result<PagedResult<AssignmentLogItem>>> Handle(GetAssignmentLogQuery query, CancellationToken cancellationToken)
    {
        // الربط بجدول العملاء يطبّق مرشح النطاق على الإسنادات أيضاً
        var rows = from a in db.CustomerAssignments.AsNoTracking()
                   join c in db.Customers.AsNoTracking() on a.CustomerId equals c.Id
                   select new { a, c.Code, c.Name };

        if (query.RepId is { } repId)
        {
            rows = rows.Where(r => r.a.RepId == repId);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            rows = rows.Where(r => r.Name.Contains(term) || r.Code.Contains(term) || r.a.RepName.Contains(term));
        }

        var total = await rows.CountAsync(cancellationToken);
        var items = await rows
            .OrderByDescending(r => r.a.AssignedAtUtc)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .Select(r => new AssignmentLogItem(
                r.a.CustomerId, r.Code, r.Name, r.a.RepName, r.a.PreviousRepName, r.a.ValidFrom, r.a.DebtResponsibility,
                r.a.Reason, r.a.AssignedByName, r.a.AssignedAtUtc))
            .ToListAsync(cancellationToken);

        return new PagedResult<AssignmentLogItem>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}
