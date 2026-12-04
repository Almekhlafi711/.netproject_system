using FluentValidation;
using SmartRep.Application.Abstractions.Approvals;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.Sales.Domain;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Returns;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Returns;

// ============================================================================
// المرتجعات (FR-12، UC-12): الفاتورة الأصلية ← الكميات والحالة والسبب ← تحقق من المتبقي ومدة السماح
// ← اعتماد من غير الطالب (BR-02) ← ترحيل: السليم للسيارة، التالف معزول، تعديل الذمة أو إشعار دائن.
// ============================================================================

public sealed record CreateReturnCommand(Guid InvoiceId, IReadOnlyList<ReturnRequestLine> Lines, string Reason) : ICommand<Guid>;

internal sealed class CreateReturnValidator : AbstractValidator<CreateReturnCommand>
{
    public CreateReturnValidator()
    {
        RuleFor(c => c.InvoiceId).NotEmpty();
        RuleFor(c => c.Reason).NotEmpty().WithMessage("سبب المرتجع مطلوب.").MaximumLength(300);
        RuleFor(c => c.Lines).NotEmpty().WithMessage("حدد صنفاً واحداً على الأقل.");
        RuleForEach(c => c.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.Quantity).GreaterThanOrEqualTo(0).LessThanOrEqualTo(100_000);
            l.RuleFor(x => x.Condition).IsInEnum();
        });
    }
}

internal sealed class CreateReturnHandler(
    ISalesDbContext db, SalesAccess access, SalesClock clock, IFieldDirectory field, IPolicyProvider policies, IApprovalService approvals)
    : ICommandHandler<CreateReturnCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateReturnCommand command, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices.Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == command.InvoiceId, cancellationToken);
        if (invoice is null)
        {
            return SalesErrors.InvoiceNotFound;
        }

        // المرتجع عملية ميدانية: داخل زيارة مفتوحة للعميل نفسه (BR-10)
        if (access.IsRep)
        {
            var visit = await field.GetOpenVisitAsync(access.UserId, cancellationToken);
            if (visit is null || visit.CustomerId != invoice.CustomerId)
            {
                return SalesErrors.NoOpenVisit;
            }
        }

        var pending = await db.Returns.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(r => r.InvoiceId == invoice.Id && r.Status == ReturnStatus.PendingApproval)
            .SelectMany(r => r.Lines)
            .GroupBy(l => l.ProductId)
            .Select(g => new { g.Key, Quantity = g.Sum(l => l.Quantity) })
            .ToDictionaryAsync(x => x.Key, x => x.Quantity, cancellationToken);

        var window = await policies.GetIntAsync(PolicyKeys.ReturnWindowDays, 30, cancellationToken);
        var created = SalesReturn.Request(invoice, access.Seller, command.Lines, command.Reason, pending, window, clock.Today, clock.UtcNow);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var ret = created.Value;
        db.Returns.Add(ret);
        await db.SaveChangesAsync(cancellationToken);

        // كل مرتجع يُعتمد من غير طالبه (BR-02)، والمستوى بحسب قيمته
        await approvals.SubmitAsync(
            new ApprovalSubmission(
                ApprovalTypes.SalesReturn, ret.Id, $"مرتجع — {ret.CustomerName}", ret.InvoiceNumber, ret.Reason, ret.Total, ret.Total,
                ret.CompanyId, ret.BranchId, ret.TeamId, ret.RepId, ret.RepName),
            cancellationToken);
        return ret.Id;
    }
}

// ---------------------------------------------------------------------------

public sealed record ApproveReturnCommand(Guid Id, string? Note) : ICommand<DecisionResult>;

internal sealed class ApproveReturnHandler(IApprovalService approvals) : ICommandHandler<ApproveReturnCommand, DecisionResult>
{
    public Task<Result<DecisionResult>> Handle(ApproveReturnCommand command, CancellationToken cancellationToken) =>
        approvals.DecideBySourceAsync(ApprovalTypes.SalesReturn, command.Id, ApprovalDecision.Approve, command.Note, cancellationToken);
}

public sealed record RejectReturnCommand(Guid Id, string Reason) : ICommand<DecisionResult>;

internal sealed class RejectReturnHandler(IApprovalService approvals) : ICommandHandler<RejectReturnCommand, DecisionResult>
{
    public Task<Result<DecisionResult>> Handle(RejectReturnCommand command, CancellationToken cancellationToken) =>
        approvals.DecideBySourceAsync(ApprovalTypes.SalesReturn, command.Id, ApprovalDecision.Reject, command.Reason, cancellationToken);
}
