using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Files;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Application.Shared;
using SmartRep.Field.Domain;
using SmartRep.Field.Domain.Finance;
using SmartRep.Field.Domain.Trips;
using SmartRep.Field.Domain.Visits;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Application.Finance;

// ============================================================================
// المصروفات
// ============================================================================

public sealed record ExpenseRow(
    Guid Id, DateOnly Date, DateTime SpentAtUtc, Guid RepId, string RepName, ExpenseCategory Category, decimal Amount, string Description, ExpenseStatus Status,
    bool HasAttachment, string? DecidedByName, string? DecisionNote);

public sealed record CategoryTotal(ExpenseCategory Category, decimal Amount, int Count);

public sealed record ExpenseList(IReadOnlyList<ExpenseRow> Items, decimal Approved, decimal Pending, decimal AutoApproveMax, IReadOnlyList<CategoryTotal> ByCategory);

public sealed record GetExpensesQuery(DateOnly? From, DateOnly? To, ExpenseStatus? Status, Guid? RepId) : IQuery<ExpenseList>;

internal sealed class GetExpensesHandler(IFieldDbContext db, IPolicyProvider policies, TimeProvider time) : IQueryHandler<GetExpensesQuery, ExpenseList>
{
    public async Task<Result<ExpenseList>> Handle(GetExpensesQuery query, CancellationToken cancellationToken)
    {
        var to = query.To ?? BusinessClock.Today(time);
        var from = query.From ?? to.AddDays(-29);
        var expenses = db.Expenses.AsNoTracking().Where(e => e.Date >= from && e.Date <= to);
        if (query.Status is { } status)
        {
            expenses = expenses.Where(e => e.Status == status);
        }

        if (query.RepId is { } rep)
        {
            expenses = expenses.Where(e => e.RepId == rep);
        }

        var rows = await expenses.OrderByDescending(e => e.SpentAtUtc).Take(500).ToListAsync(cancellationToken);
        return new ExpenseList(
            rows.Select(e => new ExpenseRow(
                e.Id, e.Date, e.SpentAtUtc, e.RepId, e.RepName, e.Category, e.Amount, e.Description, e.Status, e.Attachment is not null, e.DecidedByName, e.DecisionNote)).ToList(),
            rows.Where(e => e.Status == ExpenseStatus.Approved).Sum(e => e.Amount),
            rows.Where(e => e.Status == ExpenseStatus.PendingApproval).Sum(e => e.Amount),
            await policies.GetDecimalAsync(PolicyKeys.ExpenseAutoApproveMax, 10_000, cancellationToken),
            rows.Where(e => e.Status != ExpenseStatus.Rejected).GroupBy(e => e.Category)
                .Select(g => new CategoryTotal(g.Key, g.Sum(e => e.Amount), g.Count())).OrderByDescending(c => c.Amount).ToList());
    }
}

// ============================================================================
// الإغلاق اليومي: معاينة المندوب قبل التقديم، وسجل الإغلاقات للمشرف
// ============================================================================

public sealed record ClosingView(
    Guid Id, DateOnly Date, Guid RepId, string RepName, int Visits, int PlannedStops, double DistanceKm, int Invoices, decimal SalesTotal, decimal CashSales,
    decimal CreditSales, decimal CashCollected, decimal OtherCollected, decimal ReturnsTotal, decimal Margin, decimal ExpensesTotal, decimal ExpectedCash,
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

public sealed record GetClosingsQuery(DateOnly? From, DateOnly? To, ClosingStatus? Status) : IQuery<IReadOnlyList<ClosingView>>;

internal sealed class GetClosingsHandler(IFieldDbContext db, TimeProvider time) : IQueryHandler<GetClosingsQuery, IReadOnlyList<ClosingView>>
{
    public async Task<Result<IReadOnlyList<ClosingView>>> Handle(GetClosingsQuery query, CancellationToken cancellationToken)
    {
        var to = query.To ?? BusinessClock.Today(time);
        var from = query.From ?? to.AddDays(-13);
        var closings = db.Closings.AsNoTracking().Where(c => c.Date >= from && c.Date <= to);
        if (query.Status is { } status)
        {
            closings = closings.Where(c => c.Status == status);
        }

        var rows = await closings.OrderByDescending(c => c.Date).ThenByDescending(c => c.SubmittedAtUtc).Take(300).ToListAsync(cancellationToken);
        return rows.Select(FieldFinanceViews.Of).ToList();
    }
}

// ============================================================================
// العهد
// ============================================================================

public sealed record CustodyView(
    Guid Id, string Number, Guid HolderId, string HolderName, CustodyKind Kind, string Title, string? Description, decimal Amount, string RequestedByName,
    DateTime RequestedAtUtc, CustodyStatus Status, string? ApprovedByName, DateTime? ApprovedAtUtc, string? DeliveredByName, DateTime? DeliveredAtUtc,
    bool HasDeliveryAttachment, string? SettledByName, DateTime? SettledAtUtc, decimal? SettledAmount, string? SettlementNote, bool HasSettlementAttachment,
    string? RejectReason, bool CanManage);

public sealed record GetCustodiesQuery(CustodyStatus? Status) : IQuery<IReadOnlyList<CustodyView>>;

internal sealed class GetCustodiesHandler(IFieldDbContext db, ICurrentUser user) : IQueryHandler<GetCustodiesQuery, IReadOnlyList<CustodyView>>
{
    public async Task<Result<IReadOnlyList<CustodyView>>> Handle(GetCustodiesQuery query, CancellationToken cancellationToken)
    {
        var custodies = db.Custodies.AsNoTracking();
        if (query.Status is { } status)
        {
            custodies = custodies.Where(c => c.Status == status);
        }

        var canManage = user.HasPermission(Permissions.Field.CustodyManage);
        var rows = await custodies.OrderByDescending(c => c.RequestedAtUtc).Take(300).ToListAsync(cancellationToken);
        return rows.Select(c => new CustodyView(
            c.Id, c.Number, c.HolderId, c.HolderName, c.Kind, c.Title, c.Description, c.Amount, c.RequestedByName, c.RequestedAtUtc, c.Status, c.ApprovedByName,
            c.ApprovedAtUtc, c.DeliveredByName, c.DeliveredAtUtc, c.DeliveryAttachment is not null, c.SettledByName, c.SettledAtUtc, c.SettledAmount,
            c.SettlementNote, c.SettlementAttachment is not null, c.RejectReason, canManage)).ToList();
    }
}

// ============================================================================
// تنزيل المرفقات (ضمن نطاق المستخدم)
// ============================================================================

public enum FieldAttachmentKind
{
    Expense = 0,
    CustodyDelivery = 1,
    CustodySettlement = 2,
}

public sealed record DownloadFieldAttachmentQuery(FieldAttachmentKind Kind, Guid Id) : IQuery<FieldDownload>;

internal sealed class DownloadFieldAttachmentHandler(IFieldDbContext db, IFileStorage storage) : IQueryHandler<DownloadFieldAttachmentQuery, FieldDownload>
{
    public async Task<Result<FieldDownload>> Handle(DownloadFieldAttachmentQuery query, CancellationToken cancellationToken)
    {
        Attachment? attachment = query.Kind switch
        {
            FieldAttachmentKind.Expense => await db.Expenses.AsNoTracking().Where(e => e.Id == query.Id).Select(e => e.Attachment).FirstOrDefaultAsync(cancellationToken),
            FieldAttachmentKind.CustodyDelivery => await db.Custodies.AsNoTracking().Where(c => c.Id == query.Id).Select(c => c.DeliveryAttachment).FirstOrDefaultAsync(cancellationToken),
            _ => await db.Custodies.AsNoTracking().Where(c => c.Id == query.Id).Select(c => c.SettlementAttachment).FirstOrDefaultAsync(cancellationToken),
        };
        if (attachment is null)
        {
            return FieldErrors.ExpenseNotFound;
        }

        var stream = await storage.OpenReadAsync(attachment.StorageKey, cancellationToken);
        return stream is null ? FieldErrors.ExpenseNotFound : new FieldDownload(stream, attachment.FileName, attachment.ContentType);
    }
}
