using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.Governance.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Application.Policies;

// السياسات القابلة للتهيئة (FR-40): عرضها وتعديل قيمها.

public sealed record PolicyResponse(
    string Key, string Value, string ValueType, string Category, string Description, decimal? MinValue, decimal? MaxValue);

public sealed record GetPoliciesQuery(string? Category) : IQuery<IReadOnlyList<PolicyResponse>>;

internal sealed class GetPoliciesHandler(IGovernanceDbContext db) : IQueryHandler<GetPoliciesQuery, IReadOnlyList<PolicyResponse>>
{
    public async Task<Result<IReadOnlyList<PolicyResponse>>> Handle(GetPoliciesQuery query, CancellationToken cancellationToken)
    {
        var policies = db.SystemPolicies.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Category))
        {
            policies = policies.Where(p => p.Category == query.Category);
        }

        var items = await policies
            .OrderBy(p => p.Category).ThenBy(p => p.Key)
            .Select(p => new PolicyResponse(p.Key, p.Value, p.ValueType.ToString(), p.Category, p.Description, p.MinValue, p.MaxValue))
            .ToListAsync(cancellationToken);

        return items;
    }
}

public sealed record UpdatePolicyCommand(string Key, string Value) : ICommand;

internal sealed class UpdatePolicyValidator : AbstractValidator<UpdatePolicyCommand>
{
    public UpdatePolicyValidator()
    {
        RuleFor(c => c.Key).NotEmpty().MaximumLength(100);
        RuleFor(c => c.Value).NotNull().WithMessage("القيمة مطلوبة.").MaximumLength(1000);
    }
}

internal sealed class UpdatePolicyHandler(IGovernanceDbContext db, IPolicyCacheInvalidator cache)
    : ICommandHandler<UpdatePolicyCommand>
{
    public async Task<Result> Handle(UpdatePolicyCommand command, CancellationToken cancellationToken)
    {
        var policy = await db.SystemPolicies.FirstOrDefaultAsync(p => p.Key == command.Key, cancellationToken);
        if (policy is null)
        {
            return Result.Failure(GovernanceErrors.PolicyNotFound);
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
