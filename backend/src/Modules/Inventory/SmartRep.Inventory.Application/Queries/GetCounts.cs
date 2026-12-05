using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

public sealed record CountResponse(
    Guid Id, string Number, CountStatus Status, Guid LocationId, string LocationName, string CountedByName, DateTime CountedAtUtc,
    string? ReviewedByName, DateTime? ReviewedAtUtc, string? ReviewNote, string? Notes, int Differences, [property: CostData] decimal VarianceValue, bool CanReview,
    IReadOnlyList<DocLine> Lines);

public sealed record GetCountsQuery(CountStatus? Status) : IQuery<IReadOnlyList<CountResponse>>;

internal sealed class GetCountsHandler(IInventoryDbContext db, ICurrentUser user) : IQueryHandler<GetCountsQuery, IReadOnlyList<CountResponse>>
{
    public async Task<Result<IReadOnlyList<CountResponse>>> Handle(GetCountsQuery query, CancellationToken cancellationToken)
    {
        var counts = db.Counts.AsNoTracking().Include(c => c.Lines).AsQueryable();
        if (query.Status is { } status)
        {
            counts = counts.Where(c => c.Status == status);
        }

        var rows = await counts.OrderBy(c => c.Status).ThenByDescending(c => c.CountedAtUtc).Take(100).ToListAsync(cancellationToken);
        var reviewer = user.HasPermission(Permissions.Inventory.AdjustmentApprove);

        // العدّ أعمى: رصيد النظام والفروق لا تُعرض للعادّ قبل المراجعة، وتظهر للمراجع دائماً
        return rows.Select(c =>
        {
            var reveal = reviewer || c.Status != CountStatus.Submitted;
            return new CountResponse(
                c.Id, c.Number, c.Status, c.LocationId, c.LocationName, c.CountedByName, c.CountedAtUtc, c.ReviewedByName, c.ReviewedAtUtc, c.ReviewNote, c.Notes,
                reveal ? c.Lines.Count(l => l.Difference != 0) : 0,
                reveal ? Math.Round(c.Lines.Sum(l => l.Difference * l.UnitCost), 0) : 0,
                reviewer && c.Status == CountStatus.Submitted && c.CountedById != user.UserId && c.RepId != user.UserId,
                c.Lines.OrderBy(l => l.ProductName).Select(l => new DocLine(
                    l.ProductId, l.ProductCode, l.ProductName, l.CountedQuantity, null, l.UnitCost,
                    reveal ? l.SystemQuantity : null, reveal ? l.Difference : null)).ToList());
        }).ToList();
    }
}
