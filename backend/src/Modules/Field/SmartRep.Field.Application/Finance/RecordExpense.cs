using System.Globalization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Application.Shared;
using SmartRep.Field.Domain;
using SmartRep.Field.Domain.Finance;
using SmartRep.Field.Domain.Trips;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Application.Finance;

// تسجيل مصروف ميداني (FR-14، UC-20): ما فوق حد القبول التلقائي يطلب اعتماده في معاملته.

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
    IFieldDbContext db, FieldAccess access, FieldFiles files, IPolicyProvider policies, TimeProvider time)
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

        // فوق حد القبول التلقائي: يطلب اعتماده ويُحفظ معه في معاملة واحدة (F2.2b)
        if (expense.Status == ExpenseStatus.PendingApproval)
        {
            expense.RequestApproval(new ApprovalRequestedEvent(
                ApprovalTypes.Expense, expense.Id, $"مصروف {FieldFinanceText.Category(expense.Category)} — {expense.RepName}", null,
                string.Create(CultureInfo.InvariantCulture, $"{expense.Description} (فوق حد القبول التلقائي {limit:N0})"), expense.Amount, expense.Amount,
                expense.CompanyId, expense.BranchId, expense.TeamId, expense.RepId, expense.RepName));
        }

        db.Expenses.Add(expense);
        await db.SaveChangesAsync(cancellationToken);
        return new ExpenseResult(expense.Id, expense.Status);
    }
}
