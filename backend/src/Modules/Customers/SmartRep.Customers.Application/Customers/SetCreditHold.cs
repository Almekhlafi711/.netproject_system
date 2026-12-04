using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Customers;

/// <summary>
/// إيقاف البيع الآجل الميداني للعميل أو رفعه (D3.2): قرار محلي بسبب يمنع الآجل ويترك النقدي، ويظهر في سجل التدقيق. أما إيقاف
/// العميل كله فمن الـ ERP.
/// </summary>
public sealed record SetCreditHoldCommand(Guid Id, bool Hold, string? Reason) : ICommand;

internal sealed class SetCreditHoldValidator : AbstractValidator<SetCreditHoldCommand>
{
    public SetCreditHoldValidator()
    {
        RuleFor(c => c.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).When(c => c.Hold).WithMessage(CustomersErrors.CreditHoldReasonRequired.Message);
        RuleFor(c => c.Reason).MaximumLength(300);
    }
}

internal sealed class SetCreditHoldHandler(ICustomersDbContext db, TimeProvider time) : ICommandHandler<SetCreditHoldCommand>
{
    public async Task<Result> Handle(SetCreditHoldCommand command, CancellationToken cancellationToken)
    {
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (customer is null)
        {
            return Result.Failure(CustomersErrors.CustomerNotFound);
        }

        if (command.Hold)
        {
            customer.HoldCredit(command.Reason!.Trim(), time.GetUtcNow().UtcDateTime);
        }
        else
        {
            customer.ReleaseCredit();
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
