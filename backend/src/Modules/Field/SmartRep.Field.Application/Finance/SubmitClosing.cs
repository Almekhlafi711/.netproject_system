using System.Globalization;
using System.Text.Json;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Application.Shared;
using SmartRep.Field.Domain;
using SmartRep.Field.Domain.Finance;
using SmartRep.Field.Domain.Trips;
using SmartRep.Field.Domain.Visits;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Application.Finance;

// الإغلاق اليومي والمطابقة (FR-14، UC-19).

public sealed record ClosingResult(Guid Id, ClosingStatus Status, decimal ExpectedCash, decimal ActualCash, decimal Variance, decimal Tolerance);

/// <summary>
/// منطق الإغلاق المشترك (UC-19): لا زيارة مفتوحة ولا عملية معلّقة، ثم احتساب المتوقع من المبيعات والتحصيل والمصروفات،
/// ومطابقته بالفعلي؛ ضمن التسامح تُقفل الرحلة فوراً، وفوقه تتوقف ويُرفع الفرق للاعتماد.
/// </summary>
public sealed class ClosingService(
    IFieldDbContext db, FieldAccess access, ISalesDirectory sales, IPolicyProvider policies, IFieldRealtime realtime, TimeProvider time)
{
    public async Task<Result<ClosingResult>> CloseAsync(decimal? actualCash, IReadOnlyDictionary<string, int>? denominations, string? notes, PositionInput? position, CancellationToken cancellationToken)
    {
        var me = access.Me();
        if (me.IsFailure)
        {
            return me.Error;
        }

        var trip = await db.Trips.FirstOrDefaultAsync(t => t.RepId == me.Value.Id && t.Status != TripStatus.Closed, cancellationToken);
        if (trip is null)
        {
            return FieldErrors.NoOpenTrip;
        }

        if (trip.Status == TripStatus.ClosingPending)
        {
            return FieldErrors.ClosingAlreadyPending;
        }

        var now = time.GetUtcNow().UtcDateTime;
        if (position is { } p && trip.Record(p.ToSample(now)) is { IsSuccess: true } point)
        {
            db.GpsPoints.Add(point.Value.Point);
        }

        if (await db.Visits.AnyAsync(v => v.TripId == trip.Id && v.Status == VisitStatus.Open, cancellationToken))
        {
            return FieldErrors.OpenVisitExists;
        }

        var summary = await SummaryAsync(trip, cancellationToken);
        if (summary.Pending > 0)
        {
            return FieldErrors.PendingOperations(summary.Pending);
        }

        var day = summary.Day;
        if (actualCash is null)
        {
            if (day.ExpectedCash != 0)
            {
                return FieldErrors.ClosingCashRequired;
            }

            actualCash = 0;
        }

        var tolerance = await policies.GetDecimalAsync(PolicyKeys.ClosingCashTolerance, 1_000, cancellationToken);
        var closing = DailyClosing.Submit(
            me.Value, trip, day, actualCash.Value, tolerance, denominations is { Count: > 0 } ? JsonSerializer.Serialize(denominations) : null, notes, now);
        db.Closings.Add(closing);

        var applied = closing.Status == ClosingStatus.Closed ? trip.Close(now, false) : trip.HoldForClosing(false);
        if (applied.IsFailure)
        {
            return applied.Error;
        }

        if (closing.Status == ClosingStatus.Closed)
        {
            trip.AnnounceClosed(await VisitFactsAsync(db, trip.Id, cancellationToken));
        }
        else
        {
            // فرق فوق التسامح: الإغلاق وتعليق الرحلة وطلب اعتماد الفرق في حفظ واحد (F2.2b)
            var kind = closing.CashVariance < 0 ? "عجز" : "زيادة";
            closing.RequestApproval(new ApprovalRequestedEvent(
                ApprovalTypes.DailyClosing, closing.Id, $"إغلاق يوم {closing.Date:yyyy-MM-dd} — {closing.RepName}", null,
                string.Create(CultureInfo.InvariantCulture, $"{kind} نقدي {Math.Abs(closing.CashVariance):N0} ر.ي (التسامح {tolerance:N0})"),
                Math.Abs(closing.CashVariance), closing.ExpectedCash, closing.CompanyId, closing.BranchId, closing.TeamId, closing.RepId, closing.RepName));
        }

        await db.SaveChangesAsync(cancellationToken);

        await realtime.ActivityAsync(
            AlertMapping.Address(trip),
            new FieldActivity(trip.RepId, trip.RepName, closing.Status == ClosingStatus.Closed ? "TripClosed" : "ClosingPending", null, null, now),
            cancellationToken);
        if (closing.Status == ClosingStatus.Closed)
        {
            await realtime.PositionAsync(AlertMapping.Address(trip), Live.Of(trip, "Finished"), cancellationToken);
        }

        return new ClosingResult(closing.Id, closing.Status, closing.ExpectedCash, closing.ActualCash, closing.CashVariance, tolerance);
    }

    /// <summary>زيارات الرحلة بمددها (لتحميل وقت المندوب على كل زيارة في محرك الربحية).</summary>
    public static async Task<IReadOnlyList<VisitFact>> VisitFactsAsync(IFieldDbContext db, Guid tripId, CancellationToken cancellationToken) =>
        await db.Visits.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(v => v.TripId == tripId)
            .Select(v => new VisitFact(v.Id, v.CustomerId, v.CustomerName, v.DurationMinutes ?? 0))
            .ToListAsync(cancellationToken);

    /// <summary>المتوقع لليوم: المبيعات والتحصيل من وحدة المبيعات، والزيارات والمسافة والمصروفات من الميدان.</summary>
    public async Task<(DaySummary Day, int Pending)> SummaryAsync(Trip trip, CancellationToken cancellationToken)
    {
        var salesDay = await sales.GetRepDayAsync(trip.RepId, trip.Date, cancellationToken);
        var expenses = await db.Expenses.Where(e => e.TripId == trip.Id).Select(e => new { e.Amount, e.Status }).ToListAsync(cancellationToken);
        var visits = await db.Visits.CountAsync(v => v.TripId == trip.Id, cancellationToken);
        var day = new DaySummary(
            visits, trip.PlannedStops, trip.DistanceMeters / 1000, salesDay.Invoices, salesDay.SalesTotal, salesDay.CashSales, salesDay.CreditSales,
            salesDay.CashCollected, salesDay.OtherCollected, salesDay.ReturnsTotal, salesDay.Margin,
            expenses.Where(e => e.Status == ExpenseStatus.Approved).Sum(e => e.Amount));
        return (day, salesDay.PendingDocuments + expenses.Count(e => e.Status == ExpenseStatus.PendingApproval));
    }
}

public sealed record SubmitClosingCommand(decimal? ActualCash, IReadOnlyDictionary<string, int>? Denominations, string? Notes, PositionInput? Position) : ICommand<ClosingResult>;

internal sealed class SubmitClosingValidator : AbstractValidator<SubmitClosingCommand>
{
    public SubmitClosingValidator()
    {
        RuleFor(c => c.ActualCash).GreaterThanOrEqualTo(0).When(c => c.ActualCash is not null);
        RuleFor(c => c.Notes).MaximumLength(500);
    }
}

internal sealed class SubmitClosingHandler(ClosingService closing) : ICommandHandler<SubmitClosingCommand, ClosingResult>
{
    public Task<Result<ClosingResult>> Handle(SubmitClosingCommand command, CancellationToken cancellationToken) =>
        closing.CloseAsync(command.ActualCash, command.Denominations, command.Notes, command.Position, cancellationToken);
}
