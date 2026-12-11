using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Application.Shared;
using SmartRep.Inventory.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

/// <summary>إفادة الطرف المطلوب رده على فرق الاستلام: تأكيد أو اعتراض بملاحظة (D5.7).</summary>
public sealed record SubmitVarianceStatementCommand(Guid Id, bool Confirm, string? Note) : ICommand;

internal sealed class SubmitVarianceStatementValidator : AbstractValidator<SubmitVarianceStatementCommand>
{
    public SubmitVarianceStatementValidator()
    {
        RuleFor(c => c.Note).MaximumLength(500);
        RuleFor(c => c.Note).NotEmpty().When(c => !c.Confirm).WithMessage("اذكر سبب الاعتراض.");
    }
}

/// <summary>
/// المرسل يرد مرة واحدة، فيُطلب اعتماد مستقل من المحرك في المعاملة نفسها (الـ Outbox). الرد لا يحذف الواقعة ولا يغيّر الكميات.
/// الحالة تُقرأ خارج نطاق البيانات المعتاد: المطلوب رده قد يكون أمين مستودع لا يرى سيارة المستلم، والتحقق أنه هو الطرف.
/// </summary>
internal sealed class SubmitVarianceStatementHandler(IInventoryDbContext db, InventoryAccess access, TimeProvider time)
    : ICommandHandler<SubmitVarianceStatementCommand>
{
    public async Task<Result> Handle(SubmitVarianceStatementCommand command, CancellationToken cancellationToken)
    {
        var variance = await db.Variances.IgnoreQueryFilters([QueryFilters.DataScope]).Include(v => v.Lines)
            .FirstOrDefaultAsync(v => v.Id == command.Id, cancellationToken);
        if (variance is null || (variance.StatementPartyId != access.Me.Id && !await db.Variances.AnyAsync(v => v.Id == command.Id, cancellationToken)))
        {
            return Result.Failure(InventoryErrors.VarianceNotFound);
        }

        var result = variance.SubmitStatement(access.Me, command.Confirm, command.Note, time.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}
