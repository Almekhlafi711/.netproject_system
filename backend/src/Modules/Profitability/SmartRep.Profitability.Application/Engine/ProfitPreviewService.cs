using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Profitability.Application.Abstractions;
using SmartRep.Profitability.Application.Costs;
using SmartRep.Profitability.Domain.Costs;
using SmartRep.Profitability.Domain.Ledger;

namespace SmartRep.Profitability.Application.Engine;

/// <summary>
/// معاينة صافي ربح طلبية الشريك قبل التوريد: ما يُحسب من الطلبية نفسها بالمحرك ومعاملاته السارية (الخصم التجاري، تكلفة البضاعة،
/// عمولة إدارة الحساب، تمويل الائتمان بأجله، فرق حافز الشهر بعد هذه الطلبية)، وما لا يُعرف إلا لاحقاً (النقل والترويج)
/// يُقدَّر بنسبته الفعلية من مسحوبات الشريك في آخر 90 يوماً — ويُعلَّم تقديراً.
/// </summary>
public sealed class ProfitPreviewService(IProfitabilityDbContext db, ParameterResolver parameters) : IProfitPreview
{
    private const int HistoryDays = 90;

    public async Task<OrderProfitPreview> PreviewPartnerOrderAsync(PartnerOrderPreviewRequest request, CancellationToken cancellationToken)
    {
        var r = request;
        var p = await parameters.ForAsync(r.CompanyId, r.Date, cancellationToken);
        var gross = r.Lines.Sum(l => l.Gross);
        var trade = r.Lines.Sum(l => l.TradeDiscount);
        var net = r.Lines.Sum(l => l.Net);
        var cogs = r.Lines.Sum(l => l.Cost);
        var grossProfit = net - cogs;
        var costs = new List<PreviewItem>();

        var accountPct = p[CostKeys.PartnerAccountCommission];
        if (accountPct > 0)
        {
            costs.Add(new("commission", "عمولة إدارة الحساب والمنطقة", net * accountPct / 100, $"صافي الطلبية {N(net)} × {N(accountPct)}%"));
        }

        if (r.TermDays > 0)
        {
            var rate = p[CostKeys.CapitalRate];
            costs.Add(new("credit", "تمويل الائتمان", r.Total * rate / 100 * r.TermDays / 365, $"{N(r.Total)} × {N(rate)}% سنوياً × {r.TermDays} يوماً ÷ 365"));
        }

        // حافز الشهر: المستحق بعد هذه الطلبية ناقص ما حُمّل سابقاً عن الشهر (الفرق هو ما ستتحمله هذه الطلبية)
        var from = new DateOnly(r.Date.Year, r.Date.Month, 1);
        var month = await Ledger.Where(x => x.PartnerId == r.PartnerId && x.Date >= from && x.Date <= r.Date
                && (x.Component == ProfitComponent.GrossSales || x.Component == ProfitComponent.TradeDiscount
                    || x.Component == ProfitComponent.ReturnedSales || x.Component == ProfitComponent.Incentive))
            .GroupBy(x => x.Component).Select(g => new { g.Key, Amount = g.Sum(x => x.Amount), Quantity = g.Sum(x => x.Quantity) })
            .ToListAsync(cancellationToken);
        var monthQty = month.Where(m => m.Key is ProfitComponent.GrossSales or ProfitComponent.ReturnedSales).Sum(m => m.Quantity) + r.Lines.Sum(l => l.Quantity);
        var monthNet = month.Where(m => m.Key != ProfitComponent.Incentive).Sum(m => m.Amount) + net;
        var charged = -month.Where(m => m.Key == ProfitComponent.Incentive).Sum(m => m.Amount);
        var (due, tierPct) = ProfitEngine.IncentiveDue(monthQty, monthNet, r.Tiers);
        if (due - charged != 0)
        {
            costs.Add(new("incentive", "الحافز الكمي", due - charged,
                tierPct > 0 ? $"كمية الشهر بعد الطلبية {N(monthQty)} تبلغ شريحة {N(tierPct)}%: المستحق {N(due)} − المحمَّل سابقاً {N(charged)}"
                            : $"كمية الشهر {N(monthQty)} دون أول شريحة"));
        }

        // النقل والترويج: نسبتهما الفعلية من مسحوبات الشريك في آخر 90 يوماً
        var since = r.Date.AddDays(-HistoryDays);
        var history = await Ledger.Where(x => x.PartnerId == r.PartnerId && x.Date >= since && x.Date <= r.Date)
            .GroupBy(x => x.Component).Select(g => new { g.Key, Amount = g.Sum(x => x.Amount) }).ToListAsync(cancellationToken);
        var statement = ProfitStatement.From(history.Select(h => (h.Key, h.Amount)));
        if (statement.NetSales > 0)
        {
            foreach (var (key, name, value) in new[] { ("transport", "النقل والشحن", -statement.Transport), ("promotion", "الترويج", -statement.Promotion) })
            {
                if (value > 0)
                {
                    var ratio = value / statement.NetSales;
                    costs.Add(new(key, name, net * ratio, $"{N(ratio * 100)}% من مسحوباته في آخر {HistoryDays} يوماً × صافي الطلبية", Estimated: true));
                }
            }
        }

        costs = costs.Select(c => c with { Amount = Math.Round(c.Amount, 0) }).ToList();
        var netProfit = Math.Round(grossProfit - costs.Sum(c => c.Amount), 0);
        var margin = net == 0 ? 0 : Math.Round(netProfit / net * 100, 1);
        var loss = netProfit < 0;
        var summary = loss
            ? grossProfit <= 0
                ? $"الطلبية تُباع دون تكلفتها: الخصم التجاري {N(trade)} يتجاوز هامش الأصناف"
                : $"تكاليف القناة {N(costs.Sum(c => c.Amount))} تتجاوز مجمل الربح {N(grossProfit)}"
            : $"صافي ربح متوقع {N(netProfit)} ({N(margin)}% من الصافي)";
        return new OrderProfitPreview(Math.Round(gross, 0), Math.Round(trade, 0), Math.Round(net, 0), Math.Round(cogs, 0), Math.Round(grossProfit, 0),
            netProfit, margin, costs, loss, summary);
    }

    private IQueryable<ProfitEntry> Ledger => db.Entries.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking();

    private static string N(decimal v) => v.ToString("#,0.#", CultureInfo.InvariantCulture);
}
