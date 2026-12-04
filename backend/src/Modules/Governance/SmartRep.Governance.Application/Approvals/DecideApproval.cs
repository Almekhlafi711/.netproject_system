using FluentValidation;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Application.Approvals;

public sealed record DecideApprovalCommand(Guid Id, ApprovalDecision Decision, string? Note) : ICommand<DecisionResult>;

internal sealed class DecideApprovalValidator : AbstractValidator<DecideApprovalCommand>
{
    public DecideApprovalValidator()
    {
        RuleFor(c => c.Decision).IsInEnum();
        RuleFor(c => c.Note).MaximumLength(500);
    }
}

internal sealed class DecideApprovalHandler(ApprovalService approvals) : ICommandHandler<DecideApprovalCommand, DecisionResult>
{
    public Task<Result<DecisionResult>> Handle(DecideApprovalCommand command, CancellationToken cancellationToken) =>
        approvals.DecideAsync(command.Id, command.Decision, command.Note, cancellationToken);
}
