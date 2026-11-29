using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Profitability.Application.Abstractions;
using SmartRep.Profitability.Application.Costs;
using SmartRep.Profitability.Domain.Analysis;
using SmartRep.Profitability.Domain.Ledger;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Profitability.Application.Reports;

// ============================================================================
// تقرير كشف تحايل الأهداف (FR-28 / UC-27): يقرأ أهداف الشهر من وحدة التخطيط (في نطاق المستخدم) ومبيعات كل
// مندوب من دفتر الربحية بالفئة والصنف، ويقيّمها بقاعدة النطاق <see cref="TargetIntegrity"/>. الهوامش المرجعية
// للشركة كلها في الفترة نفسها، فيرى المشرف ومدير المبيعات الحكم نفسه على المندوب.
// ============================================================================

public sealed record TargetIntegrityRow(
    Guid TargetId, Guid RepId, string RepName, Guid? TeamId, string? TeamName, bool Approved, TargetAssessment Assessment);

public sealed record CategoryMargin(string Category, decimal NetSales, decimal Margin);

public sealed record TargetIntegrityReport(
    DateOnly Month, DateOnly From, DateOnly To, decimal Elapsed, bool IsCurrent, IReadOnlyList<DateOnly> Months,
    decimal BenchmarkMargin, decimal BenchmarkDiscount, IReadOnlyList<CategoryMargin> Margins,
    IReadOnlyList<TargetIntegrityRow> Rows, int Flagged, decimal LowMarginLoss, decimal PriceLoss);

public sealed record GetTargetIntegrityQuery(DateOnly? Month) : IQuery<TargetIntegrityReport>;

internal sealed class GetTargetIntegrityHandler(
    IProfitabilityDbContext db, IPlanDirectory plans, IOrganizationDirectory organization, ICurrentUser user, TimeProvider time)
    : IQueryHandler<GetTargetIntegrityQuery, TargetIntegrityReport>
{
    public async Task<Result<TargetIntegrityReport>> Handle(GetTargetIntegrityQuery query, CancellationToken cancellationToken)
    {
        var today = ProfitClock.Today(time);
        var months = await plans.GetTargetMonthsAsync(cancellationToken);
        var month = query.Month is { } m ? new DateOnly(m.Year, m.Month, 1) : DefaultMonth(months, today);
        var days = DateTime.DaysInMonth(month.Year, month.Month);
        var last = month.AddDays(days - 1);
        var to = last < today ? last : today;
        var isCurrent = month <= today && today <= last;
        var elapsed = month > today ? 0m : (decimal)(to.DayNumber - month.DayNumber + 1) / days;

        var targets = await plans.GetTargetsAsync(month, cancellationToken);
        var sales = (await SalesOf(db.Entries.AsNoTracking(), month, to)
                .GroupBy(e => new { e.RepId, e.Category, e.ProductId, e.Component })
                .Select(g => new { g.Key.RepId, g.Key.Category, g.Key.ProductId, g.Key.Component, Amount = g.Sum(x => x.Amount) })
                .ToListAsync(cancellationToken))
            .GroupBy(x => new { x.RepId, x.Category, x.ProductId })
            .Select(g => (RepId: g.Key.RepId!.Value, Sales: new ProductSales(g.Key.Category!, g.Key.ProductId, SalesFigures.Of(g.Select(x => (x.Component, x.Amount))))))
            .ToList();

        // المرجع: هوامش الشركة للفترة نفسها (أرقام مجمّعة لا تكشف مندوباً)
        var companyId = user.Scope.CompanyId ?? Guid.Empty;
        var standard = (await SalesOf(db.Entries.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking().Where(e => e.CompanyId == companyId), month, to)
                .GroupBy(e => new { e.Category, e.ProductId, e.Component })
                .Select(g => new { g.Key.Category, g.Key.ProductId, g.Key.Component, Amount = g.Sum(x => x.Amount) })
                .ToListAsync(cancellationToken))
            .GroupBy(x => new { x.Category, x.ProductId })
            .Select(g => new ProductSales(g.Key.Category!, g.Key.ProductId, SalesFigures.Of(g.Select(x => (x.Component, x.Amount)))))
            .ToList();
        var benchmark = MarginBenchmark.From(standard);
        var margins = benchmark.Categories.Select(c => new CategoryMargin(c.Key, Math.Round(c.Value.Net), Math.Round(c.Value.Margin * 100, 1)))
            .OrderByDescending(c => c.Margin).ToList();

        var teamIds = targets.Where(t => t.TeamId != null).Select(t => t.TeamId!.Value).Distinct().ToList();
        var teamNames = teamIds.Count == 0 ? new Dictionary<Guid, string>() : await organization.GetNamesAsync(teamIds, cancellationToken);

        var rows = targets
            .Select(t => new TargetIntegrityRow(
                t.Id, t.RepId, t.RepName, t.TeamId, t.TeamId is { } tid ? teamNames.GetValueOrDefault(tid) : null, t.Approved,
                TargetIntegrity.Assess(
                    t.Lines.Select(l => new TargetMixLine(l.Category, l.Amount)).ToList(), t.Approved,
                    sales.Where(s => s.RepId == t.RepId).Select(s => s.Sales).ToList(), benchmark, elapsed, isCurrent)))
            .OrderBy(r => r.Assessment.Verdict switch
            {
                TargetVerdicts.Gaming => 0,
                TargetVerdicts.Discounting => 1,
                TargetVerdicts.Watch => 2,
                TargetVerdicts.Behind => 3,
                _ => 4,
            })
            .ThenByDescending(r => r.Assessment.MixLoss + r.Assessment.ItemLoss)
            .ToList();

        var flagged = rows.Where(r => r.Assessment.Flagged).Select(r => r.Assessment).ToList();
        var allMonths = months.Append(new DateOnly(today.Year, today.Month, 1)).Distinct().OrderByDescending(x => x).ToList();
        return new TargetIntegrityReport(
            month, month, to, Math.Round(elapsed * 100, 1), isCurrent, allMonths,
            Math.Round(benchmark.Company.Margin * 100, 1), Math.Round(benchmark.Company.DiscountRate * 100, 1), margins, rows,
            flagged.Count, flagged.Sum(a => Math.Max(0, a.MixLoss + a.ItemLoss)), flagged.Sum(a => Math.Max(0, a.PriceLoss)));
    }

    /// <summary>قيود مبيعات القناة المباشرة المصنفة في الفترة (صافي المبيعات وتكلفتها).</summary>
    private static IQueryable<ProfitEntry> SalesOf(IQueryable<ProfitEntry> entries, DateOnly from, DateOnly to) =>
        entries.Where(e => e.Channel == Channels.Direct && e.RepId != null && e.Category != null && e.Date >= from && e.Date <= to
                           && (e.Component == ProfitComponent.GrossSales || e.Component == ProfitComponent.Discount || e.Component == ProfitComponent.ReturnedSales
                               || e.Component == ProfitComponent.Cogs || e.Component == ProfitComponent.ReturnedCogs));

    /// <summary>آخر شهر مكتمل له أهداف (فيه حكم نهائي)، وإلا الشهر الجاري.</summary>
    private static DateOnly DefaultMonth(IReadOnlyList<DateOnly> months, DateOnly today)
    {
        var current = new DateOnly(today.Year, today.Month, 1);
        var complete = months.Where(x => x < current).OrderByDescending(x => x).FirstOrDefault();
        return complete == default ? current : complete;
    }
}
