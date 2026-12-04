using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.Governance.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Application.Policies;

// تعديل قيمة سياسة ضمن حدودها (FR-40)، ممن يضبط فئتها وحده (القرار D2.2)؛ يسري فوراً ويُدقَّق بقيمته قبل وبعد.

public sealed record UpdatePolicyCommand(string Key, string Value) : ICommand;

internal sealed class UpdatePolicyValidator : AbstractValidator<UpdatePolicyCommand>
{
    public UpdatePolicyValidator()
    {
        RuleFor(c => c.Key).NotEmpty().MaximumLength(100);
        RuleFor(c => c.Value).NotNull().WithMessage("القيمة مطلوبة.").MaximumLength(1000);
    }
}

internal sealed class UpdatePolicyHandler(IGovernanceDbContext db, IPolicyCacheInvalidator cache, ICurrentUser user)
    : ICommandHandler<UpdatePolicyCommand>
{
    public async Task<Result> Handle(UpdatePolicyCommand command, CancellationToken cancellationToken)
    {
        var policy = await db.SystemPolicies.FirstOrDefaultAsync(p => p.Key == command.Key, cancellationToken);
        if (policy is null)
        {
            return Result.Failure(GovernanceErrors.PolicyNotFound);
        }

        if (!PolicyOwnership.CanManage(user.HasPermission, policy.Category))
        {
            return Result.Failure(GovernanceErrors.PolicyNotOwned(policy.Category));
        }

        var result = policy.ChangeValue(command.Value);
        if (result.IsFailure)
        {
            return result;
        }

        await db.SaveChangesAsync(cancellationToken);
        await cache.InvalidateAsync(command.Key, cancellationToken);
        return Result.Success();
    }
}
