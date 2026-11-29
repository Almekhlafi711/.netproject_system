using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Planning.Application.Abstractions;
using SmartRep.Planning.Application.Shared;
using SmartRep.Planning.Domain;
using SmartRep.Planning.Domain.RoutePlans;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Planning.Application.RoutePlans;

// ============================================================================
// استعلامات خطط السير (FR-06). المندوب يرى خططه المنشورة فقط (المسودات شأن المشرف).
// ============================================================================

public sealed record PlanSummary(
    Guid Id, string Title, Guid RepId, string RepName, PlanPeriod Period, DateOnly StartDate, DateOnly EndDate, PlanStatus Status,
    int StopsCount, int CustomersCount, int ActiveDays, string PreparedByName, string? ReviewedByName, string? ReviewNote,
    DateTime? SubmittedAtUtc, DateTime? PublishedAtUtc, bool CanEdit, bool CanApprove);

public sealed record StopResponse(
    Guid Id, DateOnly Date, int Sequence, Guid CustomerId, string CustomerCode, string CustomerName,
    VisitPurpose Purpose, TimeOnly? PlannedTime, string? Notes, decimal? Latitude, decimal? Longitude);

public sealed record PlanDetail(PlanSummary Plan, IReadOnlyList<StopResponse> Stops);

public sealed record DayRoute(Guid RepId, string? RepName, DateOnly Date, Guid? PlanId, string? PlanTitle, IReadOnlyList<StopResponse> Stops);

public sealed record RepCoverage(Guid RepId, string Name, Guid? TeamId, bool HasPlan, PlanStatus? Status, Guid? PlanId, int Stops);

public sealed record PlanningOverview(DateOnly WeekStart, DateOnly WeekEnd, int PendingApproval, int Published, int Drafts, IReadOnlyList<RepCoverage> Reps);

internal static class PlanMapping
{
    public static PlanSummary Summary(RoutePlan p, int stops, int customers, int days, ICurrentUser user) => new(
        p.Id, p.Title, p.RepId, p.RepName, p.Period, p.StartDate, p.EndDate, p.Status, stops, customers, days,
        p.PreparedByName, p.ReviewedByName, p.ReviewNote, p.SubmittedAtUtc, p.PublishedAtUtc,
        p.IsEditable && user.HasPermission(Permissions.Planning.Manage),
        p.Status == PlanStatus.PendingApproval && p.PreparedById != user.UserId && user.HasPermission(Permissions.Planning.Approve));

    public static StopResponse Stop(RoutePlanStop s) => new(
        s.Id, s.Date, s.Sequence, s.CustomerId, s.CustomerCode, s.CustomerName, s.Purpose, s.PlannedTime, s.Notes, s.Latitude, s.Longitude);

    /// <summary>المندوب لا يرى المسودات ولا الخطط المعادة.</summary>
    public static IQueryable<RoutePlan> Visible(this IQueryable<RoutePlan> plans, ICurrentUser user) =>
        user.Scope.Level == ScopeLevel.Own ? plans.Where(p => p.Status == PlanStatus.Published) : plans;
}

public sealed record GetPlansQuery(PageRequest Page, PlanStatus? Status, Guid? RepId) : IQuery<PagedResult<PlanSummary>>;

internal sealed class GetPlansHandler(IPlanningDbContext db, ICurrentUser user) : IQueryHandler<GetPlansQuery, PagedResult<PlanSummary>>
{
    public async Task<Result<PagedResult<PlanSummary>>> Handle(GetPlansQuery query, CancellationToken cancellationToken)
    {
        var plans = db.RoutePlans.AsNoTracking().Visible(user);
        if (query.Status is { } status)
        {
            plans = plans.Where(p => p.Status == status);
        }

        if (query.RepId is { } repId)
        {
            plans = plans.Where(p => p.RepId == repId);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            plans = plans.Where(p => p.Title.Contains(term) || p.RepName.Contains(term));
        }

        var total = await plans.CountAsync(cancellationToken);
        var rows = await plans
            .OrderBy(p => p.Status == PlanStatus.PendingApproval ? 0 : 1).ThenByDescending(p => p.StartDate)
            .Skip(query.Page.Skip).Take(query.Page.SafePageSize)
            .Select(p => new
            {
                Plan = p,
                Stops = p.Stops.Count,
                Customers = p.Stops.Select(s => s.CustomerId).Distinct().Count(),
                Days = p.Stops.Select(s => s.Date).Distinct().Count(),
            })
            .ToListAsync(cancellationToken);

        return new PagedResult<PlanSummary>(
            rows.Select(r => PlanMapping.Summary(r.Plan, r.Stops, r.Customers, r.Days, user)).ToList(),
            query.Page.SafePage, query.Page.SafePageSize, total);
    }
}

public sealed record GetPlanQuery(Guid Id) : IQuery<PlanDetail>;

internal sealed class GetPlanHandler(IPlanningDbContext db, ICurrentUser user) : IQueryHandler<GetPlanQuery, PlanDetail>
{
    public async Task<Result<PlanDetail>> Handle(GetPlanQuery query, CancellationToken cancellationToken)
    {
        var plan = await db.RoutePlans.AsNoTracking().Visible(user).Include(p => p.Stops).FirstOrDefaultAsync(p => p.Id == query.Id, cancellationToken);
        if (plan is null)
        {
            return PlanningErrors.PlanNotFound;
        }

        var stops = plan.Stops.OrderBy(s => s.Date).ThenBy(s => s.Sequence).Select(PlanMapping.Stop).ToList();
        var summary = PlanMapping.Summary(plan, stops.Count, stops.Select(s => s.CustomerId).Distinct().Count(), stops.Select(s => s.Date).Distinct().Count(), user);
        return new PlanDetail(summary, stops);
    }
}

/// <summary>مسار يوم محدد لمندوب من خطته المنشورة («خطتي اليوم» في تطبيق المندوب).</summary>
public sealed record GetDayRouteQuery(Guid? RepId, DateOnly Date) : IQuery<DayRoute>;

internal sealed class GetDayRouteHandler(IPlanningDbContext db, ICurrentUser user) : IQueryHandler<GetDayRouteQuery, DayRoute>
{
    public async Task<Result<DayRoute>> Handle(GetDayRouteQuery query, CancellationToken cancellationToken)
    {
        var repId = query.RepId ?? user.UserId;
        var plan = await db.RoutePlans.AsNoTracking()
            .Where(p => p.RepId == repId && p.Status == PlanStatus.Published && p.StartDate <= query.Date && p.EndDate >= query.Date)
            .OrderByDescending(p => p.PublishedAtUtc)
            .Select(p => new { p.Id, p.Title, p.RepName })
            .FirstOrDefaultAsync(cancellationToken);

        if (plan is null)
        {
            return new DayRoute(repId, null, query.Date, null, null, []);
        }

        var stops = await db.RoutePlanStops.AsNoTracking()
            .Where(s => s.RoutePlanId == plan.Id && s.Date == query.Date)
            .OrderBy(s => s.Sequence)
            .ToListAsync(cancellationToken);

        return new DayRoute(repId, plan.RepName, query.Date, plan.Id, plan.Title, stops.Select(PlanMapping.Stop).ToList());
    }
}

/// <summary>لوحة التخطيط: مَن مِن المناديب لديه خطة هذا الأسبوع ومن ليس لديه، وما ينتظر الاعتماد.</summary>
public sealed record GetPlanningOverviewQuery(DateOnly Today) : IQuery<PlanningOverview>;

internal sealed class GetPlanningOverviewHandler(IPlanningDbContext db, PlanningAccess access) : IQueryHandler<GetPlanningOverviewQuery, PlanningOverview>
{
    public async Task<Result<PlanningOverview>> Handle(GetPlanningOverviewQuery query, CancellationToken cancellationToken)
    {
        // الأسبوع يبدأ السبت (أسبوع العمل في اليمن)
        var offset = ((int)query.Today.DayOfWeek - (int)DayOfWeek.Saturday + 7) % 7;
        var weekStart = query.Today.AddDays(-offset);
        var weekEnd = weekStart.AddDays(6);

        var plans = await db.RoutePlans.AsNoTracking()
            .Where(p => p.StartDate <= weekEnd && p.EndDate >= weekStart)
            .Select(p => new { p.Id, p.RepId, p.Status, Stops = p.Stops.Count(s => s.Date >= weekStart && s.Date <= weekEnd) })
            .ToListAsync(cancellationToken);
        var counts = await db.RoutePlans.AsNoTracking().GroupBy(p => p.Status).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        var reps = await access.RepsInScopeAsync(cancellationToken);
        var coverage = reps.Select(r =>
        {
            var best = plans.Where(p => p.RepId == r.Id).OrderBy(p => p.Status == PlanStatus.Published ? 0 : 1).FirstOrDefault();
            return new RepCoverage(r.Id, r.FullName, r.TeamId, best is not null, best?.Status, best?.Id, best?.Stops ?? 0);
        }).ToList();

        return new PlanningOverview(
            weekStart, weekEnd,
            counts.GetValueOrDefault(PlanStatus.PendingApproval), counts.GetValueOrDefault(PlanStatus.Published), counts.GetValueOrDefault(PlanStatus.Draft),
            coverage);
    }
}

/// <summary>عملاء المندوب النشطون (مخزون الزيارات في محرر الخطة).</summary>
public sealed record GetRepCustomersQuery(Guid RepId) : IQuery<IReadOnlyList<DirectoryCustomer>>;

internal sealed class GetRepCustomersHandler(ICustomerDirectory customers, PlanningAccess access) : IQueryHandler<GetRepCustomersQuery, IReadOnlyList<DirectoryCustomer>>
{
    public async Task<Result<IReadOnlyList<DirectoryCustomer>>> Handle(GetRepCustomersQuery query, CancellationToken cancellationToken)
    {
        var rep = await access.FindRepAsync(query.RepId, cancellationToken);
        if (rep.IsFailure)
        {
            return rep.Error;
        }

        return Result.Success(await customers.GetRepCustomersAsync(query.RepId, cancellationToken));
    }
}
