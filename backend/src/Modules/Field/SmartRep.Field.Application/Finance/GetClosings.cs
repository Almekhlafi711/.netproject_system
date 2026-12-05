using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Application.Shared;
using SmartRep.Field.Domain.Finance;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Application.Finance;

// سجل الإغلاقات للمشرف

public sealed record GetClosingsQuery(DateOnly? From, DateOnly? To, ClosingStatus? Status) : IQuery<IReadOnlyList<ClosingView>>;

internal sealed class GetClosingsHandler(IFieldDbContext db, TimeProvider time) : IQueryHandler<GetClosingsQuery, IReadOnlyList<ClosingView>>
{
    public async Task<Result<IReadOnlyList<ClosingView>>> Handle(GetClosingsQuery query, CancellationToken cancellationToken)
    {
        var to = query.To ?? BusinessClock.Today(time);
        var from = query.From ?? to.AddDays(-13);
        var closings = db.Closings.AsNoTracking().Where(c => c.Date >= from && c.Date <= to);
        if (query.Status is { } status)
        {
            closings = closings.Where(c => c.Status == status);
        }

        var rows = await closings.OrderByDescending(c => c.Date).ThenByDescending(c => c.SubmittedAtUtc).Take(300).ToListAsync(cancellationToken);
        return rows.Select(FieldFinanceViews.Of).ToList();
    }
}
