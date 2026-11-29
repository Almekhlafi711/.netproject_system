using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Profitability.Domain.Costs;
using SmartRep.Profitability.Domain.Forecasting;
using SmartRep.Profitability.Domain.Ledger;

namespace SmartRep.Profitability.Application.Abstractions;

/// <summary>
/// جداول وحدة الربحية. قيود الربح والإنذارات تمر بمرشح النطاق (مدير المبيعات فرعه، والإدارة الشركة)،
/// ومعالجات الأحداث في الخلفية تتجاوزه صراحة لأنها تعمل بلا مستخدم حالي.
/// </summary>
public interface IProfitabilityDbContext : IUnitOfWork
{
    DbSet<CostParameter> CostParameters { get; }

    DbSet<ProfitEntry> Entries { get; }

    DbSet<ProfitAlert> Alerts { get; }

    DbSet<ProfitPosting> Postings { get; }

    DbSet<CreditAccrual> CreditAccruals { get; }

    DbSet<ProfitForecast> Forecasts { get; }

    DbSet<Recommendation> Recommendations { get; }
}
