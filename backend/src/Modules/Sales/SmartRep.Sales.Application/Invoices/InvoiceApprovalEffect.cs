using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.Sales.Domain;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Invoices;

/// <summary>
/// أثر قرار الاعتماد على الفاتورة: الاعتماد النهائي يرحّلها برقم رسمي ويخصم مخزون السيارة (بالمعتمِد الأخير)،
/// والرفض أو الإعادة يلغيها دون أثر. يُنفَّذ بعد حفظ القرار وآمن للتكرار (F2.2).
/// </summary>
public sealed class InvoiceApprovalEffect(
    ISalesDbContext db, ISalesUnitOfWork uow, SalesClock clock, IVanStock van, ICustomerDirectory customers, CreditPositions credits) : IApprovalEffect
{
    public string Type => ApprovalTypes.SalesInvoice;

    public async Task<Result> ApplyAsync(ApprovalOutcome outcome, CancellationToken cancellationToken)
    {
        var approver = new Actor(outcome.DecidedById, outcome.DecidedByName);
        if (outcome.Decision != ApprovalDecision.Approve)
        {
            var invoice = await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).FirstOrDefaultAsync(i => i.Id == outcome.SourceId, cancellationToken);
            if (invoice is null)
            {
                return Result.Failure(SalesErrors.InvoiceNotFound);
            }

            if (AlreadyDecided(invoice))
            {
                return Result.Success();
            }

            var rejected = invoice.Reject(approver, outcome.Note ?? "رُفضت", clock.UtcNow);
            if (rejected.IsSuccess)
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            return rejected;
        }

        // D7.3 (F7.5): رصيد الآجل يُحسم قبل المعاملة كما عند البيع. تعذّر ← «فشل التنفيذ» بلا أثر، فلا يُعتمد على رصيد لا يُعرف
        var basis = CreditBase.Local;
        var header = await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(i => i.Id == outcome.SourceId).Select(i => new { i.CustomerId, i.PaymentType, i.Status }).FirstOrDefaultAsync(cancellationToken);
        if (header is { PaymentType: PaymentType.Credit, Status: InvoiceStatus.PendingApproval }
            && await customers.GetSalesProfileForDecisionAsync(header.CustomerId, cancellationToken) is { } profile)
        {
            var found = await credits.GetBaseAsync(profile, cancellationToken);
            if (found.IsFailure)
            {
                return Result.Failure(found.Error);
            }

            basis = found.Value;
        }

        var posted = await uow.InTransactionAsync(async transaction =>
        {
            var invoice = await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == outcome.SourceId, cancellationToken);
            if (invoice is null)
            {
                return SalesErrors.InvoiceNotFound;
            }

            if (AlreadyDecided(invoice))
            {
                return true;
            }

            // F7.4: القرار سليم لكن الواقع تغيّر منذ طلبه؛ يُعاد الفحص تحت قفلي البيع نفسيهما قبل أي أثر
            await SalesLocks.AcquireAsync(uow, invoice.CustomerId, invoice.RepId, invoice.PaymentType, cancellationToken);
            var still = await RecheckAsync(invoice, basis, transaction, cancellationToken);
            if (still.IsFailure)
            {
                return still.Error;
            }

            var result = await InvoicePosting.PostAsync(invoice, approver, true, outcome.Note, transaction, db, uow, van, clock, cancellationToken);
            if (result.IsFailure)
            {
                return result.Error;
            }

            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(true);
        }, cancellationToken);
        return posted.IsSuccess ? Result.Success() : Result.Failure(posted.Error);
    }

    /// <summary>
    /// ما يجب أن يبقى صحيحاً لحظة الترحيل لا لحظة الطلب: العميل نشط، والآجل غير مجمَّد، والذمة المرحّلة مع الفاتورة لا تتجاوز الحد بأكثر مما اعتُمد
    /// (صفر إن لم يكن الحد سبباً في الطلب)، والمتاح في السيارة بعد حجز المعلّقات الأخرى يكفي. أي فشل يُسجَّل «فشل التنفيذ»
    /// في محرك الاعتماد وتبقى الفاتورة معلّقة بلا رقم ولا حركة ولا ذمة.
    /// </summary>
    private async Task<Result> RecheckAsync(Invoice invoice, CreditBase basis, DbTransaction transaction, CancellationToken cancellationToken)
    {
        var customer = await customers.GetSalesProfileForDecisionAsync(invoice.CustomerId, cancellationToken);
        if (customer is not { IsActive: true })
        {
            return Result.Failure(SalesErrors.CustomerInactive);
        }

        if (invoice.PaymentType == PaymentType.Credit)
        {
            if (customer.CreditHold)
            {
                return Result.Failure(SalesErrors.CreditHold(customer.CreditHoldReason));
            }

            var approved = invoice.ApprovalReasons.HasFlag(ApprovalReasons.CreditLimit)
                ? Math.Max(0, invoice.OpenBalanceAtSale + invoice.Total - invoice.CreditLimitAtSale)
                : 0;
            // يُقاس على المرحّل وحده لا على المعلّقات الأخرى: كل معلّقة أُنشئت بعدها قيست وهي داخلة فيها، فلو عُدّت هنا لتعطّلت
            // الاثنتان. والترحيل المباشر عند البيع يقيس المرحّل + المعلّق، فالمرحّل لا يتجاوز الحد إلا بتجاوز معتمَد لفاتورته
            var excess = await credits.BalanceAsync(invoice.CustomerId, basis, cancellationToken) + invoice.Total - customer.CreditLimit;
            if (excess > approved)
            {
                return Result.Failure(SalesErrors.CreditChangedSinceRequest(excess, approved));
            }
        }

        return SalesCommitments.CheckStock(
            invoice.Lines.Select(l => (l.ProductId, l.ProductName, l.Quantity)),
            await van.GetBalancesAsync(invoice.RepId, transaction, cancellationToken),
            await SalesCommitments.ReservedAsync(db, invoice.RepId, invoice.Id, cancellationToken));
    }

    /// <summary>حدث مُعاد (F2.2): خرج المستند من «بانتظار الاعتماد» بهذا القرار من قبل، فلا يُطبَّق مرتين (الإلغاء من المندوب ليس أثراً للقرار).</summary>
    private static bool AlreadyDecided(Invoice invoice) => invoice.Status is not (InvoiceStatus.PendingApproval or InvoiceStatus.Cancelled);
}
