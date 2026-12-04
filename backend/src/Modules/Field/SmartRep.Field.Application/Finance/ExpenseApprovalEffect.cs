using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Domain;
using SmartRep.Field.Domain.Finance;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Application.Finance;

/// <summary>أثر قرار المصروف: يعتمده أو يرفضه. يُنفَّذ بعد حفظ القرار وآمن للتكرار (F2.2).</summary>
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

        if (expense.Status != ExpenseStatus.PendingApproval)
        {
            return Result.Success(); // حدث مُعاد (F2.2): خرج المستند من «بانتظار الاعتماد» بهذا القرار من قبل، فلا يُطبَّق مرتين
        }

        var decided = expense.Decide(outcome.Decision == ApprovalDecision.Approve, outcome.DecidedByName, outcome.Note);
        if (decided.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return decided;
    }
}
