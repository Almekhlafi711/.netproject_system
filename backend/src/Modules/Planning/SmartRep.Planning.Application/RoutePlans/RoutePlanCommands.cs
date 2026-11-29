using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Planning.Application.Abstractions;
using SmartRep.Planning.Application.Shared;
using SmartRep.Planning.Domain;
using SmartRep.Planning.Domain.RoutePlans;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Planning.Application.RoutePlans;

// ============================================================================
// أوامر خطط السير: إنشاء ← ترتيب الزيارات ← رفع ← اعتماد أو إعادة ← نشر للمندوب.
// ============================================================================

public sealed record CreatePlanCommand(Guid RepId, PlanPeriod Period, DateOnly StartDate, string? Title) : ICommand<Guid>;

internal sealed class CreatePlanValidator : AbstractValidator<CreatePlanCommand>
{
    public CreatePlanValidator()
    {
        RuleFor(c => c.RepId).NotEmpty().WithMessage("اختر المندوب.");
        RuleFor(c => c.Period).IsInEnum();
        RuleFor(c => c.Title).MaximumLength(150);
    }
}

internal static class PlanTitles
{
    public static string Default(PlanPeriod period, DateOnly start, string rep) => period switch
    {
        PlanPeriod.Daily => $"خطة يوم {start:yyyy-MM-dd} — {rep}",
        PlanPeriod.Weekly => $"خطة أسبوع {start:yyyy-MM-dd} — {rep}",
        _ => $"خطة شهر {start:yyyy-MM} — {rep}",
    };
}

internal sealed class CreatePlanHandler(IPlanningDbContext db, PlanningAccess access) : ICommandHandler<CreatePlanCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreatePlanCommand command, CancellationToken cancellationToken)
    {
        var rep = await access.FindRepAsync(command.RepId, cancellationToken);
        if (rep.IsFailure)
        {
            return rep.Error;
        }

        var (from, to) = RoutePlan.RangeOf(command.Period, command.StartDate);
        if (await PlanRules.OverlapsAsync(db, command.RepId, from, to, null, cancellationToken))
        {
            return PlanningErrors.OverlappingPlan;
        }

        var r = rep.Value;
        var title = string.IsNullOrWhiteSpace(command.Title) ? PlanTitles.Default(command.Period, from, r.Name) : command.Title;
        var plan = RoutePlan.Create(r.CompanyId, r.BranchId, r.Id, r.Name, r.TeamId, title, command.Period, command.StartDate, access.Me);
        db.RoutePlans.Add(plan);
        await db.SaveChangesAsync(cancellationToken);
        return plan.Id;
    }
}

internal static class PlanRules
{
    /// <summary>خطة واحدة فعالة لكل مندوب في أي يوم (الخطط المعادة للتعديل لا تُحسب).</summary>
    public static Task<bool> OverlapsAsync(IPlanningDbContext db, Guid repId, DateOnly from, DateOnly to, Guid? except, CancellationToken ct) =>
        db.RoutePlans.AnyAsync(p => p.RepId == repId && p.Id != except && p.Status != PlanStatus.Returned && p.StartDate <= to && p.EndDate >= from, ct);
}

/// <summary>زيارة كما ترسلها الواجهة (بيانات العميل تُقرأ من الخادم لا من الواجهة).</summary>
public sealed record StopRequest(DateOnly Date, int Sequence, Guid CustomerId, VisitPurpose Purpose, TimeOnly? PlannedTime, string? Notes);

public sealed record SetStopsCommand(Guid PlanId, IReadOnlyList<StopRequest> Stops) : ICommand;

internal sealed class SetStopsValidator : AbstractValidator<SetStopsCommand>
{
    public SetStopsValidator()
    {
        RuleFor(c => c.Stops).NotNull().Must(s => s.Count <= 2000).WithMessage("عدد الزيارات كبير جداً.");
        RuleForEach(c => c.Stops).ChildRules(s =>
        {
            s.RuleFor(x => x.Purpose).IsInEnum();
            s.RuleFor(x => x.Notes).MaximumLength(300);
        });
    }
}

internal sealed class SetStopsHandler(IPlanningDbContext db, ICustomerDirectory customers, IPolicyProvider policies) : ICommandHandler<SetStopsCommand>
{
    public async Task<Result> Handle(SetStopsCommand command, CancellationToken cancellationToken)
    {
        var plan = await db.RoutePlans.Include(p => p.Stops).FirstOrDefaultAsync(p => p.Id == command.PlanId, cancellationToken);
        if (plan is null)
        {
            return Result.Failure(PlanningErrors.PlanNotFound);
        }

        // القسم 3.6.2: الخطة لا تشمل إلا عملاء المندوب النشطين المسندين إليه
        var ids = command.Stops.Select(s => s.CustomerId).Distinct().ToList();
        var found = (await customers.GetCustomersAsync(ids, cancellationToken)).ToDictionary(c => c.Id);
        if (ids.Any(id => !found.TryGetValue(id, out var c) || c.CurrentRepId != plan.RepId || !c.IsActive))
        {
            return Result.Failure(PlanningErrors.CustomerNotAssigned);
        }

        var max = await policies.GetIntAsync(PolicyKeys.MaxDailyVisits, 25, cancellationToken);
        var stops = command.Stops.Select(s =>
        {
            var c = found[s.CustomerId];
            return new StopInput(s.Date, s.Sequence, c.Id, c.Code, c.Name, s.Purpose, s.PlannedTime, s.Notes, c.Latitude, c.Longitude);
        }).ToList();

        var result = plan.SetStops(stops, max);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

public sealed record SubmitPlanCommand(Guid PlanId) : ICommand<PlanStatus>;

internal sealed class SubmitPlanHandler(IPlanningDbContext db, IPolicyProvider policies, TimeProvider time) : ICommandHandler<SubmitPlanCommand, PlanStatus>
{
    public async Task<Result<PlanStatus>> Handle(SubmitPlanCommand command, CancellationToken cancellationToken)
    {
        var plan = await db.RoutePlans.Include(p => p.Stops).FirstOrDefaultAsync(p => p.Id == command.PlanId, cancellationToken);
        if (plan is null)
        {
            return PlanningErrors.PlanNotFound;
        }

        var requiresApproval = await policies.GetBoolAsync(PolicyKeys.RoutePlanRequiresApproval, true, cancellationToken);
        var result = plan.Submit(requiresApproval, time.GetUtcNow().UtcDateTime);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await db.SaveChangesAsync(cancellationToken);
        return plan.Status;
    }
}

public sealed record ReviewPlanCommand(Guid PlanId, bool Approve, string? Note) : ICommand;

internal sealed class ReviewPlanHandler(IPlanningDbContext db, PlanningAccess access, TimeProvider time) : ICommandHandler<ReviewPlanCommand>
{
    public async Task<Result> Handle(ReviewPlanCommand command, CancellationToken cancellationToken)
    {
        var plan = await db.RoutePlans.FirstOrDefaultAsync(p => p.Id == command.PlanId, cancellationToken);
        if (plan is null)
        {
            return Result.Failure(PlanningErrors.PlanNotFound);
        }

        var now = time.GetUtcNow().UtcDateTime;
        var result = command.Approve ? plan.Approve(access.Me, command.Note, now) : plan.Return(access.Me, command.Note ?? string.Empty, now);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

/// <summary>نسخ خطة إلى الفترة التالية بنفس توزيع الزيارات على أيام الأسبوع (يوفر إعادة التخطيط كل أسبوع).</summary>
public sealed record CopyPlanCommand(Guid PlanId) : ICommand<Guid>;

internal sealed class CopyPlanHandler(IPlanningDbContext db, ICustomerDirectory customers, IPolicyProvider policies, PlanningAccess access)
    : ICommandHandler<CopyPlanCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CopyPlanCommand command, CancellationToken cancellationToken)
    {
        var source = await db.RoutePlans.AsNoTracking().Include(p => p.Stops).FirstOrDefaultAsync(p => p.Id == command.PlanId, cancellationToken);
        if (source is null)
        {
            return PlanningErrors.PlanNotFound;
        }

        var rep = await access.FindRepAsync(source.RepId, cancellationToken);
        if (rep.IsFailure)
        {
            return rep.Error;
        }

        var shift = source.EndDate.DayNumber - source.StartDate.DayNumber + 1;
        var nextStart = source.Period == PlanPeriod.Monthly ? source.StartDate.AddMonths(1) : source.StartDate.AddDays(shift);
        var (from, to) = RoutePlan.RangeOf(source.Period, nextStart);
        if (await PlanRules.OverlapsAsync(db, source.RepId, from, to, null, cancellationToken))
        {
            return PlanningErrors.OverlappingPlan;
        }

        var r = rep.Value;
        var copy = RoutePlan.Create(r.CompanyId, r.BranchId, r.Id, r.Name, r.TeamId, PlanTitles.Default(source.Period, from, r.Name), source.Period, nextStart, access.Me);

        // يُسقط من النسخة من لم يعد مسنداً للمندوب أو أُوقف منذ الخطة الأصلية
        var current = (await customers.GetRepCustomersAsync(source.RepId, cancellationToken)).ToDictionary(c => c.Id);
        var stops = source.Stops
            .Where(s => current.ContainsKey(s.CustomerId))
            .Select(s => (Stop: s, Date: source.Period == PlanPeriod.Monthly ? s.Date.AddMonths(1) : s.Date.AddDays(shift)))
            .Where(x => x.Date >= from && x.Date <= to)
            .Select(x =>
            {
                var c = current[x.Stop.CustomerId];
                return new StopInput(x.Date, x.Stop.Sequence, c.Id, c.Code, c.Name, x.Stop.Purpose, x.Stop.PlannedTime, x.Stop.Notes, c.Latitude, c.Longitude);
            })
            .ToList();

        var max = await policies.GetIntAsync(PolicyKeys.MaxDailyVisits, 25, cancellationToken);
        var set = copy.SetStops(stops, max);
        if (set.IsFailure)
        {
            return set.Error;
        }

        db.RoutePlans.Add(copy);
        await db.SaveChangesAsync(cancellationToken);
        return copy.Id;
    }
}
