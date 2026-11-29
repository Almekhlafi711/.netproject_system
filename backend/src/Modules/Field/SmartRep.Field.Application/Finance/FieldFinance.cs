using System.Globalization;
using System.Text.Json;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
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
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Application.Finance;

// ============================================================================
// مالية الميدان: المصروفات (UC-20)، الإغلاق اليومي والمطابقة (UC-19)، العهد والأصول (UC-22).
// كل ما يتجاوز صلاحية منفذه يدخل محرك الاعتماد الموحد، وأثر القرار ينفّذه هذا الملف (IApprovalEffect).
// ============================================================================

/// <summary>ملف مرفوع من الواجهة (صورة إيصال، محضر تسليم).</summary>
public sealed record UploadedFieldFile(string FileName, Stream Content);

/// <summary>ملف للتنزيل.</summary>
public sealed record FieldDownload(Stream Content, string FileName, string ContentType);

/// <summary>فحص المرفق من محتواه الفعلي ثم حفظه (نفس سياسة الأرشيف: لا يُقبل ملف تنفيذي أُعيدت تسميته).</summary>
public sealed class FieldFiles(IFileStorage storage)
{
    public async Task<Result<Attachment?>> SaveAsync(UploadedFieldFile? file, string category, CancellationToken cancellationToken)
    {
        if (file is null)
        {
            return Result.Success<Attachment?>(null);
        }

        var check = await storage.InspectAsync(file.Content, file.FileName, cancellationToken);
        if (!check.IsValid)
        {
            return FieldErrors.InvalidFile(file.FileName, check.Reason ?? "نوع غير مسموح");
        }

        if (file.Content.CanSeek)
        {
            file.Content.Position = 0;
        }

        var stored = await storage.SaveAsync(file.Content, check.ContentType!, category, cancellationToken);
        return new Attachment(stored.StorageKey, Path.GetFileName(file.FileName), stored.ContentType);
    }
}

// ---------------------------------------------------------------------------
// المصروفات
// ---------------------------------------------------------------------------

public sealed record ExpenseResult(Guid Id, ExpenseStatus Status);

public sealed record RecordExpenseCommand(ExpenseCategory Category, decimal Amount, string Description, UploadedFieldFile? File) : ICommand<ExpenseResult>;

internal sealed class RecordExpenseValidator : AbstractValidator<RecordExpenseCommand>
{
    public RecordExpenseValidator()
    {
        RuleFor(c => c.Category).IsInEnum();
        RuleFor(c => c.Amount).GreaterThan(0).WithMessage("المبلغ أكبر من صفر.").LessThanOrEqualTo(10_000_000);
        RuleFor(c => c.Description).NotEmpty().WithMessage("اذكر بيان المصروف.").MaximumLength(300);
    }
}

internal sealed class RecordExpenseHandler(
    IFieldDbContext db, FieldAccess access, FieldFiles files, IPolicyProvider policies, IApprovalService approvals, TimeProvider time)
    : ICommandHandler<RecordExpenseCommand, ExpenseResult>
{
    public async Task<Result<ExpenseResult>> Handle(RecordExpenseCommand command, CancellationToken cancellationToken)
    {
        var me = access.Me();
        if (me.IsFailure)
        {
            return me.Error;
        }

        var trip = await db.Trips.FirstOrDefaultAsync(t => t.RepId == me.Value.Id && t.Status == TripStatus.Open, cancellationToken);
        if (trip is null)
        {
            return FieldErrors.NoOpenTrip;
        }

        var attachment = await files.SaveAsync(command.File, "expenses", cancellationToken);
        if (attachment.IsFailure)
        {
            return attachment.Error;
        }

        var limit = await policies.GetDecimalAsync(PolicyKeys.ExpenseAutoApproveMax, 10_000, cancellationToken);
        var created = Expense.Record(
            me.Value, trip, command.Category, command.Amount, command.Description, attachment.Value, limit, BusinessClock.Today(time), time.GetUtcNow().UtcDateTime);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var expense = created.Value;
        db.Expenses.Add(expense);
        await db.SaveChangesAsync(cancellationToken);

        if (expense.Status == ExpenseStatus.PendingApproval)
        {
            await approvals.SubmitAsync(
                new ApprovalSubmission(
                    ApprovalTypes.Expense, expense.Id, $"مصروف {FieldFinanceText.Category(expense.Category)} — {expense.RepName}", null,
                    string.Create(CultureInfo.InvariantCulture, $"{expense.Description} (فوق حد القبول التلقائي {limit:N0})"), expense.Amount, expense.Amount,
                    expense.CompanyId, expense.BranchId, expense.TeamId, expense.RepId, expense.RepName),
                cancellationToken);
        }

        return new ExpenseResult(expense.Id, expense.Status);
    }
}

public static class FieldFinanceText
{
    public static string Category(ExpenseCategory c) => c switch
    {
        ExpenseCategory.Fuel => "وقود",
        ExpenseCategory.Meals => "وجبات",
        ExpenseCategory.Maintenance => "صيانة",
        ExpenseCategory.Parking => "مواقف ورسوم",
        ExpenseCategory.Loading => "تحميل وتنزيل",
        ExpenseCategory.Communication => "اتصالات",
        _ => "أخرى",
    };
}

public sealed class ExpenseApprovalEffect(IFieldDbContext db) : IApprovalEffect
{
    public string Type => ApprovalTypes.Expense;

    public async Task<Result> ApplyAsync(ApprovalOutcome outcome, CancellationToken cancellationToken)
    {
        var expense = await db.Expenses.IgnoreQueryFilters([QueryFilters.DataScope]).FirstOrDefaultAsync(e => e.Id == outcome.SourceId, cancellationToken);
        if (expense is null)
        {
            return Result.Failure(FieldErrors.ExpenseNotFound);
        }

        var decided = expense.Decide(outcome.Decision == ApprovalDecision.Approve, outcome.DecidedByName, outcome.Note);
        if (decided.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return decided;
    }
}

// ---------------------------------------------------------------------------
// الإغلاق اليومي
// ---------------------------------------------------------------------------

public sealed record ClosingResult(Guid Id, ClosingStatus Status, decimal ExpectedCash, decimal ActualCash, decimal Variance, decimal Tolerance);

/// <summary>
/// منطق الإغلاق المشترك (UC-19): لا زيارة مفتوحة ولا عملية معلّقة، ثم احتساب المتوقع من المبيعات والتحصيل والمصروفات،
/// ومطابقته بالفعلي؛ ضمن التسامح تُقفل الرحلة فوراً، وفوقه تتوقف ويُرفع الفرق للاعتماد.
/// </summary>
public sealed class ClosingService(
    IFieldDbContext db, FieldAccess access, ISalesDirectory sales, IPolicyProvider policies, IApprovalService approvals, IFieldRealtime realtime, TimeProvider time)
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

        await db.SaveChangesAsync(cancellationToken);

        if (closing.Status == ClosingStatus.PendingApproval)
        {
            var kind = closing.CashVariance < 0 ? "عجز" : "زيادة";
            await approvals.SubmitAsync(
                new ApprovalSubmission(
                    ApprovalTypes.DailyClosing, closing.Id, $"إغلاق يوم {closing.Date:yyyy-MM-dd} — {closing.RepName}", null,
                    string.Create(CultureInfo.InvariantCulture, $"{kind} نقدي {Math.Abs(closing.CashVariance):N0} ر.ي (التسامح {tolerance:N0})"),
                    Math.Abs(closing.CashVariance), closing.ExpectedCash, closing.CompanyId, closing.BranchId, closing.TeamId, closing.RepId, closing.RepName),
                cancellationToken);
        }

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

public sealed class ClosingApprovalEffect(IFieldDbContext db, TimeProvider time) : IApprovalEffect
{
    public string Type => ApprovalTypes.DailyClosing;

    public async Task<Result> ApplyAsync(ApprovalOutcome outcome, CancellationToken cancellationToken)
    {
        var closing = await db.Closings.IgnoreQueryFilters([QueryFilters.DataScope]).FirstOrDefaultAsync(c => c.Id == outcome.SourceId, cancellationToken);
        if (closing is null)
        {
            return Result.Failure(FieldErrors.ClosingNotFound);
        }

        var approve = outcome.Decision == ApprovalDecision.Approve;
        var decided = closing.Decide(approve, outcome.DecidedByName, outcome.Note);
        if (decided.IsFailure)
        {
            return decided;
        }

        var trip = await db.Trips.IgnoreQueryFilters([QueryFilters.DataScope]).FirstAsync(t => t.Id == closing.TripId, cancellationToken);
        if (approve)
        {
            var closed = trip.Close(time.GetUtcNow().UtcDateTime, false);
            if (closed.IsFailure)
            {
                return closed;
            }

            trip.AnnounceClosed(await ClosingService.VisitFactsAsync(db, trip.Id, cancellationToken));
        }
        else
        {
            // الإعادة: تعود الرحلة مفتوحة فيعيد المندوب العد ويقدّم إغلاقاً جديداً
            trip.ReopenForCorrection();
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ---------------------------------------------------------------------------
// العهد
// ---------------------------------------------------------------------------

public sealed record RequestCustodyCommand(Guid? HolderId, CustodyKind Kind, string Title, string? Description, decimal Amount) : ICommand<Guid>;

internal sealed class RequestCustodyValidator : AbstractValidator<RequestCustodyCommand>
{
    public RequestCustodyValidator()
    {
        RuleFor(c => c.Kind).IsInEnum();
        RuleFor(c => c.Title).NotEmpty().WithMessage("اذكر العهدة المطلوبة.").MaximumLength(150);
        RuleFor(c => c.Description).MaximumLength(500);
        RuleFor(c => c.Amount).GreaterThan(0).WithMessage("القيمة أكبر من صفر.").LessThanOrEqualTo(100_000_000);
    }
}

internal sealed class RequestCustodyHandler(
    IFieldDbContext db, FieldAccess access, ICurrentUser user, IFieldNumbers numbers, IApprovalService approvals, TimeProvider time)
    : ICommandHandler<RequestCustodyCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestCustodyCommand command, CancellationToken cancellationToken)
    {
        var scope = user.Scope;
        if (scope.CompanyId is not { } companyId || scope.BranchId is not { } branchId)
        {
            return FieldErrors.CustodyHolderInvalid;
        }

        // المندوب يطلب لنفسه؛ والمشرف يطلب لأحد مناديب نطاقه
        (Guid Id, string Name, Guid? TeamId) holder;
        if (access.Me() is { IsSuccess: true } me)
        {
            holder = (me.Value.Id, me.Value.Name, me.Value.TeamId);
        }
        else
        {
            var rep = (await access.RepsInScopeAsync(cancellationToken)).FirstOrDefault(r => r.Id == command.HolderId);
            if (rep is null)
            {
                return FieldErrors.CustodyHolderInvalid;
            }

            holder = (rep.Id, rep.FullName, rep.TeamId);
        }

        var requester = access.Viewer;
        var custody = Custody.Request(
            await numbers.NextAsync("CUS", branchId, cancellationToken), companyId, branchId, holder.TeamId, (holder.Id, holder.Name),
            command.Kind, command.Title, command.Description, command.Amount, requester, time.GetUtcNow().UtcDateTime);
        db.Custodies.Add(custody);
        await db.SaveChangesAsync(cancellationToken);

        await approvals.SubmitAsync(
            new ApprovalSubmission(
                ApprovalTypes.Custody, custody.Id, $"عهدة {(custody.Kind == CustodyKind.Cash ? "نقدية" : "أصل")} — {custody.HolderName}", custody.Number,
                custody.Title, custody.Amount, custody.Amount, companyId, branchId, holder.TeamId, requester.Id, requester.Name),
            cancellationToken);
        return custody.Id;
    }
}

public sealed record DeliverCustodyCommand(Guid Id, UploadedFieldFile? File) : ICommand;

internal sealed class DeliverCustodyHandler(IFieldDbContext db, FieldAccess access, FieldFiles files, TimeProvider time) : ICommandHandler<DeliverCustodyCommand>
{
    public async Task<Result> Handle(DeliverCustodyCommand command, CancellationToken cancellationToken)
    {
        var custody = await db.Custodies.FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (custody is null)
        {
            return Result.Failure(FieldErrors.CustodyNotFound);
        }

        var attachment = await files.SaveAsync(command.File, "custody", cancellationToken);
        if (attachment.IsFailure)
        {
            return Result.Failure(attachment.Error);
        }

        var result = custody.Deliver(access.Viewer.Name, attachment.Value, time.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

public sealed record SettleCustodyCommand(Guid Id, decimal SettledAmount, string? Note, UploadedFieldFile? File) : ICommand;

internal sealed class SettleCustodyHandler(IFieldDbContext db, FieldAccess access, FieldFiles files, TimeProvider time) : ICommandHandler<SettleCustodyCommand>
{
    public async Task<Result> Handle(SettleCustodyCommand command, CancellationToken cancellationToken)
    {
        var custody = await db.Custodies.FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (custody is null)
        {
            return Result.Failure(FieldErrors.CustodyNotFound);
        }

        var attachment = await files.SaveAsync(command.File, "custody", cancellationToken);
        if (attachment.IsFailure)
        {
            return Result.Failure(attachment.Error);
        }

        var result = custody.Settle(access.Viewer.Name, command.SettledAmount, command.Note, attachment.Value, time.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

public sealed class CustodyApprovalEffect(IFieldDbContext db, TimeProvider time) : IApprovalEffect
{
    public string Type => ApprovalTypes.Custody;

    public async Task<Result> ApplyAsync(ApprovalOutcome outcome, CancellationToken cancellationToken)
    {
        var custody = await db.Custodies.IgnoreQueryFilters([QueryFilters.DataScope]).FirstOrDefaultAsync(c => c.Id == outcome.SourceId, cancellationToken);
        if (custody is null)
        {
            return Result.Failure(FieldErrors.CustodyNotFound);
        }

        var decided = custody.Decide(outcome.Decision == ApprovalDecision.Approve, outcome.DecidedByName, outcome.Note, time.GetUtcNow().UtcDateTime);
        if (decided.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return decided;
    }
}
