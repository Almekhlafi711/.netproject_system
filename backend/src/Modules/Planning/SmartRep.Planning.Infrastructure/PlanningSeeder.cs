using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Planning.Domain.RoutePlans;
using SmartRep.Planning.Domain.Targets;
using SmartRep.Planning.Infrastructure.Persistence;

namespace SmartRep.Planning.Infrastructure;

/// <summary>مندوب تجريبي للتخطيط مع عملائه (بيئة التطوير فقط).</summary>
public sealed record DemoPlanRep(Guid Id, string Name, Guid? TeamId, IReadOnlyList<DirectoryCustomer> Customers);

/// <summary>
/// خطط وأهداف تجريبية: خطة أسبوع منشورة لبعض المناديب، وخطة بانتظار الاعتماد، وأهداف شهرية بمزيجها
/// (تُبنى بعد زرع تاريخ المبيعات من مبيعات الشهر السابق فعلياً). آمن للتكرار.
/// </summary>
public sealed class PlanningSeeder(PlanningDbContext db, TimeProvider time)
{
    public async Task SeedDemoAsync(Guid companyId, Guid branchId, IReadOnlyList<DemoPlanRep> reps, (Guid Id, string Name) supervisor, CancellationToken cancellationToken)
    {
        if (await db.RoutePlans.IgnoreQueryFilters().AnyAsync(p => p.CompanyId == companyId, cancellationToken))
        {
            return;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now);
        var weekStart = today.AddDays(-(((int)today.DayOfWeek - (int)DayOfWeek.Saturday + 7) % 7));
        var preparer = new Person(supervisor.Id, supervisor.Name);
        var reviewer = new Person(Guid.Empty, "مدير المبيعات (تجريبي)");

        for (var i = 0; i < reps.Count; i++)
        {
            var rep = reps[i];
            if (rep.Customers.Count == 0)
            {
                continue;
            }

            var plan = RoutePlan.Create(companyId, branchId, rep.Id, rep.Name, rep.TeamId, $"خطة الأسبوع — {rep.Name}", PlanPeriod.Weekly, weekStart, preparer);

            // كل عميل يُزار مرتين في الأسبوع على أيام متباعدة (السبت والثلاثاء مثلاً)
            var stops = new List<StopInput>();
            for (var day = 0; day < 6; day++)
            {
                var date = weekStart.AddDays(day);
                var todays = rep.Customers.Where((_, k) => k % 3 == day % 3).ToList();
                stops.AddRange(todays.Select((c, k) => new StopInput(
                    date, k + 1, c.Id, c.Code, c.Name, k == 0 && day % 2 == 1 ? VisitPurpose.Collection : VisitPurpose.Sales,
                    new TimeOnly(8 + (k * 2), 30), null, c.Latitude, c.Longitude)));
            }

            plan.SetStops(stops, 80);
            plan.Submit(requiresApproval: true, now.AddDays(-2));
            if (i != 1)
            {
                plan.Approve(reviewer, "معتمدة", now.AddDays(-1)); // المندوب الثاني تبقى خطته بانتظار الاعتماد
            }

            db.RoutePlans.Add(plan);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// أهداف شهر تجريبية بمزيجها، يضعها مشرف كل فريق ويعتمدها مدير المبيعات (BR-02)، ويبقى هدف آخر مندوب
    /// مسودة إن طُلب (لعرض دورة الاعتماد). لا يزرع شيئاً إن وُجدت أهداف للشهر — والأهداف المعتمدة لا تُعدَّل.
    /// </summary>
    public async Task SeedTargetsAsync(
        Guid companyId, Guid branchId, DateOnly month, IReadOnlyList<DemoTarget> targets, Person approver, bool leaveLastDraft, CancellationToken cancellationToken)
    {
        var first = SalesTarget.MonthOf(month);
        if (targets.Count == 0
            || await db.SalesTargets.IgnoreQueryFilters().AnyAsync(t => t.CompanyId == companyId && t.Month == first, cancellationToken))
        {
            return;
        }

        // الاعتماد قبل بداية الشهر بأيام كما يحدث فعلاً
        var approvedAt = first.AddDays(-3).ToDateTime(new TimeOnly(9, 0));
        for (var i = 0; i < targets.Count; i++)
        {
            var demo = targets[i];
            var created = SalesTarget.Create(companyId, branchId, demo.Rep, demo.TeamId, first, demo.Mix, demo.Notes, demo.SetBy);
            if (created.IsFailure)
            {
                continue;
            }

            if (!(leaveLastDraft && i == targets.Count - 1))
            {
                created.Value.Approve(approver, approvedAt);
            }

            db.SalesTargets.Add(created.Value);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>هدف تجريبي لمندوب: من وضعه ومزيجه.</summary>
public sealed record DemoTarget(Person Rep, Guid? TeamId, Person SetBy, IReadOnlyCollection<MixInput> Mix, string? Notes);
