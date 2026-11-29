using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.Organization.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Application.Branches;

// حالة الاستخدام: إيقاف فرع. نوقفه ولا نحذفه حفاظاً على تاريخ عملياته للتحليل.

public sealed record DeactivateBranchCommand(Guid Id) : ICommand;

internal sealed class DeactivateBranchHandler(IOrganizationDbContext db) : ICommandHandler<DeactivateBranchCommand>
{
    public async Task<Result> Handle(DeactivateBranchCommand command, CancellationToken cancellationToken)
    {
        var branch = await db.Branches.FirstOrDefaultAsync(b => b.Id == command.Id, cancellationToken);
        if (branch is null)
        {
            return Result.Failure(OrganizationErrors.BranchNotFound);
        }

        var hasActiveChildren =
            await db.Territories.AnyAsync(t => t.BranchId == branch.Id && t.IsActive, cancellationToken)
            || await db.Teams.AnyAsync(t => t.BranchId == branch.Id && t.IsActive, cancellationToken);

        // القاعدة نفسها داخل الكيان؛ المعالج يجلب البيانات فقط ويترك القرار للنطاق
        var result = branch.Deactivate(hasActiveChildren);
        if (result.IsFailure)
        {
            return result;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
