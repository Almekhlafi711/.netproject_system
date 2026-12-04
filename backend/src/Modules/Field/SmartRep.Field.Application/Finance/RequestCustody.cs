using FluentValidation;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Application.Shared;
using SmartRep.Field.Domain;
using SmartRep.Field.Domain.Finance;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Application.Finance;

// طلب عهدة (FR-16، UC-22): كل عهدة تطلب اعتمادها في معاملتها.

public sealed record RequestCustodyCommand(Guid? HolderId, CustodyKind Kind, string Title, string? Description, decimal Amount) : ICommand<Guid>;

internal sealed class RequestCustodyValidator : AbstractValidator<RequestCustodyCommand>
{
    public RequestCustodyValidator()
    {
        RuleFor(c => c.Kind).IsInEnum();
        RuleFor(c => c.Title).NotEmpty().WithMessage("اذكر العهدة المطلوبة.").MaximumLength(150);
        RuleFor(c => c.Description).MaximumLength(500);
        RuleFor(c => c.Amount).GreaterThan(0).WithMessage("القيمة أكبر من صفر.").LessThanOrEqualTo(100_000_000);
    }
}

internal sealed class RequestCustodyHandler(
    IFieldDbContext db, FieldAccess access, ICurrentUser user, IFieldNumbers numbers, TimeProvider time)
    : ICommandHandler<RequestCustodyCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestCustodyCommand command, CancellationToken cancellationToken)
    {
        var scope = user.Scope;
        if (scope.CompanyId is not { } companyId || scope.BranchId is not { } branchId)
        {
            return FieldErrors.CustodyHolderInvalid;
        }

        // المندوب يطلب لنفسه؛ والمشرف يطلب لأحد مناديب نطاقه
        (Guid Id, string Name, Guid? TeamId) holder;
        if (access.Me() is { IsSuccess: true } me)
        {
            holder = (me.Value.Id, me.Value.Name, me.Value.TeamId);
        }
        else
        {
            var rep = (await access.RepsInScopeAsync(cancellationToken)).FirstOrDefault(r => r.Id == command.HolderId);
            if (rep is null)
            {
                return FieldErrors.CustodyHolderInvalid;
            }

            holder = (rep.Id, rep.FullName, rep.TeamId);
        }

        var requester = access.Viewer;
        var custody = Custody.Request(
            await numbers.NextAsync("CUS", branchId, cancellationToken), companyId, branchId, holder.TeamId, (holder.Id, holder.Name),
            command.Kind, command.Title, command.Description, command.Amount, requester, time.GetUtcNow().UtcDateTime);

        // كل عهدة تُعتمد، وطلبها يُحفظ معها في معاملتها (F2.2b)
        custody.RequestApproval(new ApprovalRequestedEvent(
            ApprovalTypes.Custody, custody.Id, $"عهدة {(custody.Kind == CustodyKind.Cash ? "نقدية" : "أصل")} — {custody.HolderName}", custody.Number,
            custody.Title, custody.Amount, custody.Amount, companyId, branchId, holder.TeamId, requester.Id, requester.Name));
        db.Custodies.Add(custody);
        await db.SaveChangesAsync(cancellationToken);
        return custody.Id;
    }
}
