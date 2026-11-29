using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Profitability.Application.Abstractions;
using SmartRep.Profitability.Application.Costs;
using SmartRep.Profitability.Domain.Analysis;
using SmartRep.Profitability.Domain.Ledger;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Profitability.Application.Reports;

// ============================================================================
// كشف حقيقة الهوامش لدى الشركاء: لكل موزع ووكيل مزيج مسحوباته بالفئات مقابل مزيج مبيعات الشركة، وما يضيع من مجمل
// الربح بسبب اختياره الأصناف ضعيفة الهامش (MixAnalysis). المرجع هو الشركة كلها لا نطاق المستخدم، فلا يتغير الحكم بمن يشاهد.
// ============================================================================

public sealed record PartnerMixRow(Guid PartnerId, string PartnerName, string Kind, string? TerritoryName, MixAssessment Assessment);

public sealed record PartnerMixReport(
    DateOnly From, DateOnly To, decimal BenchmarkMargin, IReadOnlyList<MixCategoryMargin> Categories, IReadOnlyList<PartnerMixRow> Rows, int Flagged, decimal MixLoss);

public sealed record MixCategoryMargin(string Category, decimal Margin, decimal Share, bool Strategic);

public sealed record GetPartnerMixQuery(DateOnly? From, DateOnly? To) : IQuery<PartnerMixReport>;

internal sealed class GetPartnerMixHandler(IProfitabilityDbContext db, IOrganizationDirectory organization, TimeProvider time)
    : IQueryHandler<GetPartnerMixQuery, PartnerMixReport>
{
    public async Task<Result<PartnerMixReport>> Handle(GetPartnerMixQuery query, CancellationToken cancellationToken)
    {
        var (from, to) = new ProfitFilter(query.From, query.To).Period(ProfitClock.Today(time));

        // المرجع: الشركة كلها (بلا مرشح نطاق)
        var company = await db.Entries.IgnoreQueryFilters([SmartRep.Application.Abstractions.Data.QueryFilters.DataScope]).AsNoTracking()
            .Where(e => e.Date >= from && e.Date <= to && e.Category != null
                        && (e.Component == ProfitComponent.GrossSales || e.Component == ProfitComponent.Cogs || e.Component == ProfitComponent.Discount || e.Component == ProfitComponent.TradeDiscount))
            .GroupBy(e => new { e.Category, e.Component }).Select(g => new { g.Key.Category, g.Key.Component, Amount = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);
        var companyFigures = Figures(company.Select(c => (c.Category!, c.Component, c.Amount)));

        var partners = await db.Entries.AsNoTracking()
            .Where(e => e.Date >= from && e.Date <= to && e.PartnerId != null && e.Category != null
                        && (e.Component == ProfitComponent.GrossSales || e.Component == ProfitComponent.Cogs || e.Component == ProfitComponent.TradeDiscount))
            .GroupBy(e => new { e.PartnerId, e.PartnerName, e.Channel, e.TerritoryId, e.Category, e.Component })
            .Select(g => new { g.Key.PartnerId, g.Key.PartnerName, g.Key.Channel, g.Key.TerritoryId, g.Key.Category, g.Key.Component, Amount = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);

        var territories = partners.Where(p => p.TerritoryId != null).Select(p => p.TerritoryId!.Value).Distinct().ToList();
        var names = territories.Count == 0 ? new Dictionary<Guid, string>() : await organization.GetNamesAsync(territories, cancellationToken);

        var rows = partners.GroupBy(p => new { p.PartnerId, p.PartnerName, p.Channel })
            .Select(g =>
            {
                var assessment = MixAnalysis.Assess(Figures(g.Select(x => (x.Category!, x.Component, x.Amount))), companyFigures);
                var territory = g.Select(x => x.TerritoryId).FirstOrDefault(t => t != null);
                return new PartnerMixRow(g.Key.PartnerId!.Value, g.Key.PartnerName ?? "—", g.Key.Channel, territory is { } t ? names.GetValueOrDefault(t) : null, assessment);
            })
            .OrderBy(r => r.Assessment.Verdict).ThenByDescending(r => r.Assessment.MixLoss)
            .ToList();

        var (margins, average) = MixAnalysis.CompanyMargins(companyFigures);
        var total = companyFigures.Sum(c => c.GrossSales);
        var categories = companyFigures.Where(c => c.GrossSales > 0)
            .Select(c => new MixCategoryMargin(c.Category, margins[c.Category], Math.Round(c.GrossSales / total * 100, 1), margins[c.Category] > average))
            .OrderByDescending(c => c.Margin).ToList();
        return new PartnerMixReport(from, to, average, categories, rows, rows.Count(r => r.Assessment.Verdict == MixVerdict.LowMarginPull), rows.Sum(r => r.Assessment.MixLoss));
    }

    /// <summary>أرقام الفئات من مجاميع الدفتر: الإجمالي، والتكلفة موجبة، والصافي بعد الخصومات.</summary>
    private static List<CategoryFigures> Figures(IEnumerable<(string Category, ProfitComponent Component, decimal Amount)> rows) =>
        rows.GroupBy(r => r.Category)
            .Select(g =>
            {
                decimal S(ProfitComponent c) => g.Where(x => x.Component == c).Sum(x => x.Amount);
                var gross = S(ProfitComponent.GrossSales);
                return new CategoryFigures(g.Key, gross, -S(ProfitComponent.Cogs), gross + S(ProfitComponent.Discount) + S(ProfitComponent.TradeDiscount));
            })
            .ToList();
}
