using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Application.Shared;
using SmartRep.Field.Domain.Finance;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Application.Finance;

// المصروفات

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
