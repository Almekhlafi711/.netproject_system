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

/// <summary>
/// أثر قرار الاعتماد على المرتجع: الاعتماد يرحّله برقم رسمي، ويعيد السليم لسيارة المندوب، ويعدّل رصيد الفاتورة
/// أو يصدر إشعاراً دائناً بما زاد؛ والرفض أو الإعادة يغلقه دون أثر.
/// </summary>
public sealed class ReturnApprovalEffect(ISalesDbContext db, ISalesUnitOfWork uow, SalesClock clock, IVanStock van) : IApprovalEffect
{
    public string Type => ApprovalTypes.SalesReturn;

    public async Task<Result> ApplyAsync(ApprovalOutcome outcome, CancellationToken cancellationToken)
    {
        var approver = new Actor(outcome.DecidedById, outcome.DecidedByName);
        if (outcome.Decision != ApprovalDecision.Approve)
        {
            var pending = await db.Returns.IgnoreQueryFilters([QueryFilters.DataScope]).FirstOrDefaultAsync(r => r.Id == outcome.SourceId, cancellationToken);
            if (pending is null)
            {
                return Result.Failure(SalesErrors.ReturnNotFound);
            }

            var rejected = pending.Reject(approver, outcome.Note ?? "رُفض", clock.UtcNow);
            if (rejected.IsSuccess)
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            return rejected;
        }

        var posted = await uow.InTransactionAsync(async transaction =>
        {
            var ret = await db.Returns.IgnoreQueryFilters([QueryFilters.DataScope]).Include(r => r.Lines).FirstOrDefaultAsync(r => r.Id == outcome.SourceId, cancellationToken);
            if (ret is null)
            {
                return SalesErrors.ReturnNotFound;
            }

            var invoice = await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).Include(i => i.Lines)
                .FirstAsync(i => i.Id == ret.InvoiceId, cancellationToken);

            var number = await uow.NextNumberAsync("SRT", ret.BranchId, cancellationToken);
            var approved = ret.Approve(approver, number, invoice, clock.UtcNow, outcome.Note);
            if (approved.IsFailure)
            {
                return approved.Error;
            }

            if (approved.Value > 0)
            {
                var noteNumber = await uow.NextNumberAsync("CRN", ret.BranchId, cancellationToken);
                var credit = CreditNote.ForReturn(noteNumber, ret, approved.Value, clock.Today, clock.UtcNow);
                db.CreditNotes.Add(credit);
                ret.LinkCreditNote(credit.Id);
            }

            // السليم يعود لمخزون سيارة المندوب، والتالف يُعزل (لا يدخل رصيداً قابلاً للبيع)
            var sound = ret.Lines.Where(l => l.Condition == ItemCondition.Sound)
                .Select(l => new VanStockLine(l.ProductId, l.ProductCode, l.ProductName, l.Quantity, l.UnitCost)).ToList();
            if (sound.Count > 0)
            {
                var stock = await van.PostAsync(
                    new VanStockPosting(ret.RepId, VanMovementKind.Return, "SalesReturn", ret.Id, number, sound, approver.Id, approver.Name),
                    transaction, cancellationToken);
                if (stock.IsFailure)
                {
                    return stock.Error;
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(true);
        }, cancellationToken);
        return posted.IsSuccess ? Result.Success() : Result.Failure(posted.Error);
    }
}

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
