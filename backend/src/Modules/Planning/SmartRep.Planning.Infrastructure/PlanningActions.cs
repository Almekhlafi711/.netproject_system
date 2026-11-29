using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Planning.Domain;
using SmartRep.Planning.Domain.RoutePlans;
using SmartRep.Planning.Domain.Targets;
using SmartRep.Planning.Infrastructure.Persistence;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Planning.Infrastructure;

/// <summary>
/// تنفيذ <see cref="IPlanningActions"/>: مسودات تخطيط من توصية معتمدة. معرّف المندوب يأتي من توصية حسمها المخوَّل،
/// فتُقرأ بيانات المندوب (شركته وفرعه وفريقه) من آخر هدف أو خطة له دون مرشح نطاق المستخدم الحالي.
/// </summary>
internal sealed class PlanningActions(PlanningDbContext db) : IPlanningActions
{
    public async Task<Result<Guid>> ProposeTargetAsync(
        Guid repId, DateOnly month, IReadOnlyList<ProposedMixLine> mix, string note, Guid byId, string byName, CancellationToken cancellationToken)
    {
        var first = SalesTarget.MonthOf(month);
        var targets = db.SalesTargets.IgnoreQueryFilters([QueryFilters.DataScope]).Include(t => t.Lines);
        var existing = await targets.FirstOrDefaultAsync(t => t.RepId == repId && t.Month == first, cancellationToken);
        var lines = mix.Select(m => new MixInput(m.Category, m.Amount, m.Quantity)).ToList();
        if (existing is not null)
        {
            // مسودة قائمة تُحدَّث بالمزيج المقترح؛ والمعتمد لا يُمس (TargetApproved)
            var updated = existing.SetMix(lines, note);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            await db.SaveChangesAsync(cancellationToken);
            return existing.Id;
        }

        var reference = await targets.Where(t => t.RepId == repId).OrderByDescending(t => t.Month).FirstOrDefaultAsync(cancellationToken);
        if (reference is null)
        {
            return PlanningErrors.RepNotFound;
        }

        var created = SalesTarget.Create(
            reference.CompanyId, reference.BranchId, new Person(repId, reference.RepName), reference.TeamId, first, lines, note, new Person(byId, byName));
        if (created.IsFailure)
        {
            return created.Error;
        }

        db.SalesTargets.Add(created.Value);
        await db.SaveChangesAsync(cancellationToken);
        return created.Value.Id;
    }

    public async Task<Result<Guid>> ProposeRoutePlanAsync(
        Guid repId, IReadOnlyCollection<Guid> excludeCustomerIds, string note, Guid byId, string byName, CancellationToken cancellationToken)
    {
        var plans = db.RoutePlans.IgnoreQueryFilters([QueryFilters.DataScope]).Include(p => p.Stops);
        var source = await plans.Where(p => p.RepId == repId && p.Status == PlanStatus.Published)
            .OrderByDescending(p => p.StartDate).FirstOrDefaultAsync(cancellationToken);
        if (source is null)
        {
            return PlanningErrors.PlanNotFound;
        }

        // الأسبوع التالي لآخر خطة منشورة بالأيام نفسها، بلا العملاء المستبعدين
        var shift = Math.Max(7, (int)Math.Ceiling((DateOnly.FromDateTime(DateTime.UtcNow).DayNumber - source.StartDate.DayNumber + 1) / 7.0) * 7);
        var start = source.StartDate.AddDays(shift);
        var stops = source.Stops
            .Where(s => !excludeCustomerIds.Contains(s.CustomerId))
            .Select(s => new StopInput(s.Date.AddDays(shift), s.Sequence, s.CustomerId, s.CustomerCode, s.CustomerName, s.Purpose, s.PlannedTime, s.Notes, s.Latitude, s.Longitude))
            .ToList();
        if (stops.Count == 0)
        {
            return PlanningErrors.EmptyPlan;
        }

        var (from, to) = RoutePlan.RangeOf(source.Period, start);
        var overlapping = await plans.FirstOrDefaultAsync(p => p.RepId == repId && p.StartDate <= to && p.EndDate >= from, cancellationToken);
        RoutePlan plan;
        if (overlapping is not null)
        {
            if (!overlapping.IsEditable)
            {
                return PlanningErrors.OverlappingPlan;
            }

            plan = overlapping;
        }
        else
        {
            plan = RoutePlan.Create(source.CompanyId, source.BranchId, repId, source.RepName, source.TeamId, $"خطة مقترحة — {note}", source.Period, start, new Person(byId, byName));
            db.RoutePlans.Add(plan);
        }

        var set = plan.SetStops(stops, int.MaxValue);
        if (set.IsFailure)
        {
            return set.Error;
        }

        await db.SaveChangesAsync(cancellationToken);
        return plan.Id;
    }
}
