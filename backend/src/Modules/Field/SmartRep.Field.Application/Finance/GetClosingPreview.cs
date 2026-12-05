using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Application.Shared;
using SmartRep.Field.Domain.Finance;
using SmartRep.Field.Domain.Trips;
using SmartRep.Field.Domain.Visits;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Application.Finance;

// الإغلاق اليومي: معاينة المندوب قبل التقديم

public sealed record ClosingView(
    Guid Id, DateOnly Date, Guid RepId, string RepName, int Visits, int PlannedStops, double DistanceKm, int Invoices, decimal SalesTotal, decimal CashSales,
    decimal CreditSales, decimal CashCollected, decimal OtherCollected, decimal ReturnsTotal, [property: CostData] decimal Margin, decimal ExpensesTotal, decimal ExpectedCash,
    decimal Reimbursement, decimal ActualCash, decimal CashVariance, decimal Tolerance, IReadOnlyDictionary<string, int>? Denominations, string? Notes, ClosingStatus Status,
    DateTime SubmittedAtUtc, string? DecidedByName, string? DecisionNote);

public sealed record ClosingPreview(
    bool HasTrip, string? TripStatus, DateOnly? Date, int Visits, int PlannedStops, double DistanceKm, int Invoices, decimal SalesTotal, decimal CashSales,
    decimal CreditSales, decimal CashCollected, decimal OtherCollected, decimal ReturnsTotal, decimal ExpensesTotal, decimal ExpectedCash, decimal Reimbursement, decimal Tolerance,
    int PendingOperations, bool HasOpenVisit, IReadOnlyList<int> Denominations, ClosingView? Latest);

public sealed record GetClosingPreviewQuery : IQuery<ClosingPreview>;

internal sealed class GetClosingPreviewHandler(IFieldDbContext db, FieldAccess access, ClosingService closing, IPolicyProvider policies)
    : IQueryHandler<GetClosingPreviewQuery, ClosingPreview>
{
    // فئات الريال اليمني المتداولة (لعدّ النقد بالفئات بدل رقم إجمالي واحد)
    private static readonly int[] Denominations = [1000, 500, 250, 200, 100, 50];

    public async Task<Result<ClosingPreview>> Handle(GetClosingPreviewQuery query, CancellationToken cancellationToken)
    {
        var me = access.Me();
        if (me.IsFailure)
        {
            return me.Error;
        }

        var tolerance = await policies.GetDecimalAsync(PolicyKeys.ClosingCashTolerance, 1_000, cancellationToken);
        var trip = await db.Trips.AsNoTracking().Where(t => t.RepId == me.Value.Id).OrderByDescending(t => t.StartedAtUtc).FirstOrDefaultAsync(cancellationToken);
        var latest = trip is null ? null : await db.Closings.AsNoTracking().Where(c => c.TripId == trip.Id).OrderByDescending(c => c.SubmittedAtUtc).FirstOrDefaultAsync(cancellationToken);
        if (trip is null || trip.Status == TripStatus.Closed)
        {
            return new ClosingPreview(false, trip?.Status.ToString(), trip?.Date, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, tolerance, 0, false, Denominations,
                latest is null ? null : FieldFinanceViews.Of(latest));
        }

        var (day, pending) = await closing.SummaryAsync(trip, cancellationToken);
        var openVisit = await db.Visits.AnyAsync(v => v.TripId == trip.Id && v.Status == VisitStatus.Open, cancellationToken);
        return new ClosingPreview(
            true, trip.Status.ToString(), trip.Date, day.Visits, day.PlannedStops, Math.Round(day.DistanceKm, 2), day.Invoices, day.SalesTotal, day.CashSales,
            day.CreditSales, day.CashCollected, day.OtherCollected, day.ReturnsTotal, day.ExpensesTotal, day.ExpectedCash, day.Reimbursement, tolerance, pending, openVisit,
            Denominations, latest is null ? null : FieldFinanceViews.Of(latest));
    }
}

public static class FieldFinanceViews
{
    public static ClosingView Of(DailyClosing c) => new(
        c.Id, c.Date, c.RepId, c.RepName, c.Visits, c.PlannedStops, c.DistanceKm, c.Invoices, c.SalesTotal, c.CashSales, c.CreditSales, c.CashCollected,
        c.OtherCollected, c.ReturnsTotal, c.Margin, c.ExpensesTotal, c.ExpectedCash, c.Reimbursement, c.ActualCash, c.CashVariance, c.Tolerance,
        c.DenominationsJson is null ? null : JsonSerializer.Deserialize<Dictionary<string, int>>(c.DenominationsJson), c.Notes, c.Status, c.SubmittedAtUtc,
        c.DecidedByName, c.DecisionNote);
}
