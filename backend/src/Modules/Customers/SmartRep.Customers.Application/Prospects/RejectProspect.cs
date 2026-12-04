using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Application.Shared;
using SmartRep.Customers.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Prospects;

public sealed record RejectProspectCommand(Guid Id, string Reason) : ICommand;

internal sealed class RejectProspectValidator : AbstractValidator<RejectProspectCommand>
{
    public RejectProspectValidator() =>
        RuleFor(c => c.Reason).NotEmpty().WithMessage("سبب الرفض مطلوب.").MaximumLength(500);
}

internal sealed class RejectProspectHandler(ICustomersDbContext db, ICurrentUser currentUser, TimeProvider time) : ICommandHandler<RejectProspectCommand>
{
    public async Task<Result> Handle(RejectProspectCommand command, CancellationToken cancellationToken)
    {
        var prospect = await db.TargetCustomers.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (prospect is null)
        {
            return Result.Failure(CustomersErrors.ProspectNotFound);
        }

        var result = prospect.Reject(currentUser.UserId, Actor.NameOf(currentUser), command.Reason, time.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}
