using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Application.Shared;
using SmartRep.Inventory.Application.Variances;
using SmartRep.Inventory.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

/// <summary>إعادة تنفيذ تسوية معتمدة تعذّر تنفيذها (رصيد، تكلفة، جرد مفتوح) بعد زوال سببها.</summary>
public sealed record RetryVarianceSettlementCommand(Guid Id) : ICommand;

/// <summary>
/// لمن يملك اعتماد الفروق وليس طرفاً في الواقعة (D5.8). تنفّذ الحركات كلها أو لا شيء، ومرة واحدة: الحالة بعد التنفيذ
/// «مسوّاة» فلا تُعاد، والفهرس الفريد يمنع تكرار الحركة نفسها.
/// </summary>
internal sealed class RetryVarianceSettlementHandler(
    IInventoryDbContext db, InventoryAccess access, VarianceExecution execution, TimeProvider time)
    : ICommandHandler<RetryVarianceSettlementCommand>
{
    public async Task<Result> Handle(RetryVarianceSettlementCommand command, CancellationToken cancellationToken)
    {
        var variance = await db.Variances.AsNoTracking().FirstOrDefaultAsync(v => v.Id == command.Id, cancellationToken);
        if (variance is null)
        {
            return Result.Failure(InventoryErrors.VarianceNotFound);
        }

        if (variance.IsParty(access.Me.Id))
        {
            return Result.Failure(InventoryErrors.VarianceParty);
        }

        return await execution.ApproveAsync(command.Id, access.Me, variance.DecisionNote, time.GetUtcNow().UtcDateTime, retry: true, cancellationToken);
    }
}
