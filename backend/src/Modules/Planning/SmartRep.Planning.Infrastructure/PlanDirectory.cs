using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Planning.Domain.RoutePlans;
using SmartRep.Planning.Domain.Targets;
using SmartRep.Planning.Infrastructure.Persistence;

namespace SmartRep.Planning.Infrastructure;

/// <summary>تنفيذ عقد <see cref="IPlanDirectory"/>: الخطط المنشورة فقط والأهداف بمزيجها، ومرشح النطاق مفعّل.</summary>
internal sealed class PlanDirectory(PlanningDbContext db) : IPlanDirectory
{
    public async Task<IReadOnlyList<PlannedStop>> GetDayStopsAsync(Guid repId, DateOnly date, CancellationToken cancellationToken) =>
        (await GetDayStopsAsync([repId], date, cancellationToken)).Select(x => x.Stop).ToList();

    public async Task<IReadOnlyList<(Guid RepId, PlannedStop Stop)>> GetDayStopsAsync(IReadOnlyCollection<Guid> repIds, DateOnly date, CancellationToken cancellationToken)
    {
        if (repIds.Count == 0)
        {
            return [];
        }

        var rows = await (from p in db.RoutePlans.AsNoTracking()
                          join s in db.RoutePlanStops.AsNoTracking() on p.Id equals s.RoutePlanId
                          where repIds.Contains(p.RepId) && p.Status == PlanStatus.Published && s.Date == date
                          orderby p.RepId, s.Sequence
                          select new { p.RepId, s.RoutePlanId, s.CustomerId, s.CustomerName, s.Sequence, s.PlannedTime, s.Latitude, s.Longitude })
            .ToListAsync(cancellationToken);

        return rows.Select(r => (r.RepId, new PlannedStop(r.RoutePlanId, r.CustomerId, r.CustomerName, r.Sequence, r.PlannedTime, r.Latitude, r.Longitude))).ToList();
    }

    public async Task<IReadOnlyList<DirectoryTarget>> GetTargetsAsync(DateOnly month, CancellationToken cancellationToken)
    {
        var first = SalesTarget.MonthOf(month);
        var targets = await db.SalesTargets.AsNoTracking().Include(t => t.Lines)
            .Where(t => t.Month == first)
            .OrderBy(t => t.RepName)
            .ToListAsync(cancellationToken);
        return targets.Select(t => new DirectoryTarget(
                t.Id, t.RepId, t.RepName, t.TeamId, t.Month, t.AmountTarget, t.QuantityTarget, t.Status == TargetStatus.Approved,
                t.Lines.OrderByDescending(l => l.Amount).Select(l => new DirectoryTargetLine(l.Category, l.Amount, l.Quantity)).ToList()))
            .ToList();
    }

    public async Task<IReadOnlyList<DateOnly>> GetTargetMonthsAsync(CancellationToken cancellationToken) =>
        await db.SalesTargets.AsNoTracking().Select(t => t.Month).Distinct().OrderByDescending(m => m).ToListAsync(cancellationToken);
}
