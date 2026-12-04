using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.Sales.Domain;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Returns;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Returns;

/// <summary>
/// أثر قرار الاعتماد على المرتجع: الاعتماد يرحّله برقم رسمي، ويعيد السليم لسيارة المندوب، ويعدّل رصيد الفاتورة
/// أو يصدر إشعاراً دائناً بما زاد؛ والرفض أو الإعادة يغلقه دون أثر. يُنفَّذ بعد حفظ القرار وآمن للتكرار (F2.2).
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

            if (pending.Status != ReturnStatus.PendingApproval)
            {
                return Result.Success(); // حدث مُعاد (F2.2): خرج المستند من «بانتظار الاعتماد» بهذا القرار من قبل، فلا يُطبَّق مرتين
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

            if (ret.Status != ReturnStatus.PendingApproval)
            {
                return true; // حدث مُعاد (F2.2): خرج المستند من «بانتظار الاعتماد» بهذا القرار من قبل، فلا يُطبَّق مرتين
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
