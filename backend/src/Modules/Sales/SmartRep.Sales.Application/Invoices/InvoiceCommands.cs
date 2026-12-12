using System.Data.Common;
using System.Globalization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.Sales.Domain;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Receipts;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Invoices;

// ============================================================================
// البيع الميداني (FR-09، FR-10، UC-10):
// زيارة مفتوحة ← تسعير بقائمة العميل ← تحقق من رصيد السيارة (BR-05) ← تحقق ائتماني وخصم (BR-06)
// ← ترحيل برقم رسمي وخصم المخزون وقيد الذمة في معاملة واحدة، أو إيقاف بانتظار الاعتماد.
// ============================================================================

/// <summary>نتيجة إنشاء/اعتماد الفاتورة: الرقم يظهر فقط إن رُحّلت.</summary>
public sealed record InvoiceResult(Guid Id, string? Number, InvoiceStatus Status, ApprovalReasons Reasons, Guid? ReceiptId);

internal sealed class SaleLinesValidator : AbstractValidator<IReadOnlyList<SaleLineInput>>
{
    public SaleLinesValidator()
    {
        RuleFor(l => l).NotEmpty().WithMessage("أضف صنفاً واحداً على الأقل.").Must(l => l.Count <= 200).WithMessage("الحد الأقصى 200 سطر.");
        RuleForEach(l => l).ChildRules(line =>
        {
            line.RuleFor(x => x.Quantity).GreaterThan(0).WithMessage("الكمية أكبر من صفر.").LessThanOrEqualTo(100_000);
            line.RuleFor(x => x.DiscountPercent).InclusiveBetween(0, 100).WithMessage("الخصم بين 0 و 100%.");
        });
    }
}

/// <summary>الترحيل المشترك بين البيع المباشر واعتماد الفاتورة المعلّقة.</summary>
internal static class InvoicePosting
{
    /// <returns>معرّف سند القبض التلقائي للفاتورة النقدية، أو Guid.Empty للآجلة.</returns>
    public static async Task<Result<Guid>> PostAsync(
        Invoice invoice, Actor by, bool asApprover, string? note, DbTransaction transaction,
        ISalesDbContext db, ISalesUnitOfWork uow, IVanStock van, SalesClock clock, CancellationToken cancellationToken)
    {
        var number = await uow.NextNumberAsync("INV", invoice.BranchId, cancellationToken);
        var posted = invoice.Post(number, clock.Today, clock.UtcNow, asApprover ? by : null, note);
        if (posted.IsFailure)
        {
            return posted.Error;
        }

        // BR-05: الخصم من سيارة المندوب البائع داخل المعاملة نفسها؛ إن نقص صنف يُلغى كل شيء
        var stock = await van.PostAsync(
            new VanStockPosting(
                invoice.RepId, VanMovementKind.Sale, "Invoice", invoice.Id, number,
                invoice.Lines.Select(l => new VanStockLine(l.ProductId, l.ProductCode, l.ProductName, l.Quantity, l.UnitCost)).ToList(),
                by.Id, by.Name),
            transaction,
            cancellationToken);
        if (stock.IsFailure)
        {
            return stock.Error;
        }

        if (invoice.PaymentType != PaymentType.Cash || invoice.Total <= 0)
        {
            return Guid.Empty;
        }

        // الفاتورة النقدية تُسدَّد لحظة إصدارها بسند قبض تلقائي يدخل نقدية عهدة المندوب
        var receiptNumber = await uow.NextNumberAsync("RCP", invoice.BranchId, cancellationToken);
        var customer = new CustomerSnapshot(
            invoice.CustomerId, invoice.CustomerCode, invoice.CustomerName, invoice.CompanyId, invoice.BranchId, invoice.PriceListId, invoice.CreditLimitAtSale, 0);
        var receipt = Receipt.Create(
            receiptNumber, customer, new SellerSnapshot(invoice.RepId, invoice.RepName, invoice.TeamId), invoice.Total, PaymentMethod.Cash, null,
            [(invoice, invoice.Total)], clock.Today, clock.UtcNow, invoice.VisitId, $"سداد نقدي للفاتورة {number}", automatic: true);
        if (receipt.IsFailure)
        {
            return receipt.Error;
        }

        db.Receipts.Add(receipt.Value);
        return receipt.Value.Id;
    }
}

// ---------------------------------------------------------------------------

/// <summary>DocumentId: هوية الفاتورة يولّدها الجهاز مرة لكل بيع ويعيدها مع كل إعادة إرسال (F7.1).</summary>
public sealed record CreateInvoiceCommand(
    Guid CustomerId, PaymentType PaymentType, IReadOnlyList<SaleLineInput> Lines, string? Notes, Guid DocumentId) : ICommand<InvoiceResult>;

internal sealed class CreateInvoiceValidator : AbstractValidator<CreateInvoiceCommand>
{
    public CreateInvoiceValidator()
    {
        RuleFor(c => c.CustomerId).NotEmpty();
        RuleFor(c => c.DocumentId).NotEmpty().WithMessage("معرّف المستند مطلوب: يولّده الجهاز لكل فاتورة ويعيده مع كل إعادة.");
        RuleFor(c => c.PaymentType).IsInEnum();
        RuleFor(c => c.Lines).SetValidator(new SaleLinesValidator());
        RuleFor(c => c.Notes).MaximumLength(500);
    }
}

internal sealed class CreateInvoiceHandler(
    ISalesDbContext db,
    ISalesUnitOfWork uow,
    CreditPositions credits,
    SalesAccess access,
    SalesClock clock,
    CustomerProfiles customers,
    InvoicePricer pricer,
    IVanStock van,
    IFieldDirectory field,
    IPolicyProvider policies) : ICommandHandler<CreateInvoiceCommand, InvoiceResult>
{
    public async Task<Result<InvoiceResult>> Handle(CreateInvoiceCommand command, CancellationToken cancellationToken)
    {
        // F7.1: الفاتورة نفسها أُرسلت من قبل (بمفتاح طلب آخر، أو بعد إغلاق الزيارة) ← تُعاد كما هي ولا تُنشأ ثانية
        var identity = SalesDocuments.Identity(command.DocumentId, command with { DocumentId = Guid.Empty });
        if (await ExistingAsync(identity, cancellationToken) is { } existing)
        {
            return existing;
        }

        // BR-10 وشرط UC-10: رحلة مفتوحة وزيارة مفتوحة للعميل نفسه
        if (!await field.HasOpenTripAsync(access.UserId, cancellationToken))
        {
            return SalesErrors.NoOpenTrip;
        }

        var visit = await field.GetOpenVisitAsync(access.UserId, cancellationToken);
        if (visit is null || visit.CustomerId != command.CustomerId)
        {
            return SalesErrors.NoOpenVisit;
        }

        var profile = await customers.GetAsync(command.CustomerId, cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        if (!profile.Value.IsActive)
        {
            return SalesErrors.CustomerInactive;
        }

        // FR-31: البيع الآجل مجمَّد لهذا العميل بتوصية معتمدة — نقداً فقط حتى يُرفع التجميد
        if (command.PaymentType == PaymentType.Credit && profile.Value.CreditHold)
        {
            return SalesErrors.CreditHold(profile.Value.CreditHoldReason);
        }

        // D7.3 (F7.5): مصدر رصيد الآجل يُحسم قبل المعاملة (قد يسأل الـ ERP). تعذّر اللحظي والمحفوظ ← يُمنع الآجل، والنقدي لا يسأل
        var basis = CreditBase.Local;
        if (command.PaymentType == PaymentType.Credit)
        {
            var found = await credits.GetBaseAsync(profile.Value, cancellationToken);
            if (found.IsFailure)
            {
                return found.Error;
            }

            basis = found.Value;
        }

        var priced = await pricer.PriceAsync(profile.Value.PriceListId, command.Lines, clock.Today, cancellationToken);
        if (priced.IsFailure)
        {
            return priced.Error;
        }

        // فحص مبكر برسالة واضحة: المتاح = رصيد السيارة − المحجوز لفواتيرها المعلّقة (D7.2). ويُعاد داخل المعاملة تحت القفل
        var saleLines = priced.Value.Lines.Select(l => (l.Product.ProductId, l.Product.Name, l.Quantity)).ToList();
        var early = SalesCommitments.CheckStock(
            saleLines, await van.GetBalancesAsync(access.UserId, cancellationToken),
            await SalesCommitments.ReservedAsync(db, access.UserId, null, cancellationToken));
        if (early.IsFailure)
        {
            return early.Error;
        }

        var maxDiscount = await policies.GetDecimalAsync(PolicyKeys.RepMaxDiscountPercent, 5, cancellationToken);
        var snapshot = CustomerProfiles.Snapshot(profile.Value);
        var list = priced.Value.List;

        return await uow.InTransactionAsync(async transaction =>
        {
            // طلبان متزامنان بالمعرّف نفسه: الثاني يصطدم بالقيد الفريد فتُعاد معاملته وتجد الأولى هنا
            if (await ExistingAsync(identity, cancellationToken) is { } raced)
            {
                return raced;
            }

            // F7.4: قفل ائتمان العميل (للآجل) ثم قفل السيارة، فلا يقرأ بيعان متزامنان أو بيع واعتماد التعرّضَ والمتاحَ نفسيهما
            await SalesLocks.AcquireAsync(uow, snapshot.Id, access.UserId, command.PaymentType, cancellationToken);
            var inStock = SalesCommitments.CheckStock(
                saleLines, await van.GetBalancesAsync(access.UserId, transaction, cancellationToken),
                await SalesCommitments.ReservedAsync(db, access.UserId, null, cancellationToken));
            if (inStock.IsFailure)
            {
                return inStock.Error;
            }

            // التعرّض = الرصيد (رصيد الـ ERP + غير المنعكس فيه، أو الذمة المحلية) + الآجل المعلّق: الحد يُقاس على كل ما التُزم به
            var openBalance = await credits.BalanceAsync(snapshot.Id, basis, cancellationToken)
                + await SalesCommitments.PendingCreditAsync(db, snapshot.Id, cancellationToken);
            var created = Invoice.Create(
                snapshot, access.Seller, command.PaymentType, priced.Value.Lines, (list.Id, list.Name), openBalance, maxDiscount,
                visit.VisitId, visit.TripId, clock.Today, command.Notes, identity, basis.Check);
            if (created.IsFailure)
            {
                return created.Error;
            }

            var invoice = created.Value;
            db.Invoices.Add(invoice);

            Guid? receiptId = null;
            if (invoice.ApprovalReasons == ApprovalReasons.None)
            {
                var posted = await InvoicePosting.PostAsync(invoice, access.Me, false, null, transaction, db, uow, van, clock, cancellationToken);
                if (posted.IsFailure)
                {
                    return posted.Error;
                }

                receiptId = posted.Value == Guid.Empty ? null : posted.Value;
            }
            else
            {
                // BR-06 + FR-38: الفاتورة الموقوفة تطلب اعتمادها في معاملتها (المستوى بحسب مبلغ التجاوز)، فتُحفظ مع طلبها أو لا تُحفظ
                invoice.RequestApproval(InvoiceApproval.Request(invoice, openBalance, maxDiscount));
            }

            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(new InvoiceResult(invoice.Id, invoice.Number, invoice.Status, invoice.ApprovalReasons, receiptId));
        }, cancellationToken);
    }

    private async Task<Result<InvoiceResult>?> ExistingAsync(DocumentIdentity identity, CancellationToken cancellationToken)
    {
        var found = await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(i => i.DocumentId == identity.Id)
            .Select(i => new { i.Id, i.RepId, i.SourceHash, i.Number, i.Status, i.ApprovalReasons })
            .FirstOrDefaultAsync(cancellationToken);
        if (found is null)
        {
            return null;
        }

        if (!SalesDocuments.IsSame(found.RepId, found.SourceHash, access.UserId, identity))
        {
            return SalesErrors.DocumentIdReused;
        }

        var receiptId = await db.Receipts.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(r => r.IsAutomatic && r.Allocations.Any(a => a.InvoiceId == found.Id))
            .Select(r => (Guid?)r.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return new InvoiceResult(found.Id, found.Number, found.Status, found.ApprovalReasons, receiptId);
    }
}

/// <summary>بيانات طلب اعتماد الفاتورة: المبلغ الحاكم هو قيمة التجاوز (فوق الحد) أو قيمة الخصم، أيهما أكبر.</summary>
internal static class InvoiceApproval
{
    public static ApprovalRequestedEvent Request(Invoice invoice, decimal openBalance, decimal maxDiscount)
    {
        var reasons = new List<string>();
        decimal amount = 0;
        if (invoice.ApprovalReasons.HasFlag(ApprovalReasons.CreditLimit))
        {
            var excess = openBalance + invoice.Total - invoice.CreditLimitAtSale;
            reasons.Add(string.Create(CultureInfo.InvariantCulture, $"تجاوز الحد الائتماني بـ {excess:N0} ر.ي"));
            amount = Math.Max(amount, excess);
        }

        if (invoice.ApprovalReasons.HasFlag(ApprovalReasons.Discount))
        {
            var manual = invoice.Lines.Max(l => l.ManualDiscountPercent);
            reasons.Add(string.Create(CultureInfo.InvariantCulture, $"خصم يدوي {manual:0.#}% يتجاوز الصلاحية {maxDiscount:0.#}%"));
            amount = Math.Max(amount, invoice.DiscountAmount);
        }

        return new ApprovalRequestedEvent(
            ApprovalTypes.SalesInvoice, invoice.Id, $"فاتورة {(invoice.PaymentType == PaymentType.Credit ? "آجلة" : "نقدية")} — {invoice.CustomerName}", null,
            string.Join("، ", reasons), amount, invoice.Total, invoice.CompanyId, invoice.BranchId, invoice.TeamId, invoice.RepId, invoice.RepName);
    }
}

// ---------------------------------------------------------------------------
// القرار على الفاتورة من شاشاتها يمر بمحرك الاعتماد نفسه (المستويات وفصل المهام والتصعيد)

public sealed record ApproveInvoiceCommand(Guid Id, string? Note) : ICommand<DecisionResult>;

internal sealed class ApproveInvoiceHandler(IApprovalService approvals) : ICommandHandler<ApproveInvoiceCommand, DecisionResult>
{
    public Task<Result<DecisionResult>> Handle(ApproveInvoiceCommand command, CancellationToken cancellationToken) =>
        approvals.DecideBySourceAsync(ApprovalTypes.SalesInvoice, command.Id, ApprovalDecision.Approve, command.Note, cancellationToken);
}

public sealed record RejectInvoiceCommand(Guid Id, string Reason) : ICommand<DecisionResult>;

internal sealed class RejectInvoiceHandler(IApprovalService approvals) : ICommandHandler<RejectInvoiceCommand, DecisionResult>
{
    public Task<Result<DecisionResult>> Handle(RejectInvoiceCommand command, CancellationToken cancellationToken) =>
        approvals.DecideBySourceAsync(ApprovalTypes.SalesInvoice, command.Id, ApprovalDecision.Reject, command.Reason, cancellationToken);
}

public sealed record CancelInvoiceCommand(Guid Id) : ICommand;

internal sealed class CancelInvoiceHandler(ISalesDbContext db, SalesAccess access) : ICommandHandler<CancelInvoiceCommand>
{
    public async Task<Result> Handle(CancelInvoiceCommand command, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.Id == command.Id, cancellationToken);
        if (invoice is null)
        {
            return Result.Failure(SalesErrors.InvoiceNotFound);
        }

        // الإلغاء وسحب طلب الاعتماد في حفظ واحد (F2.2b)
        var result = invoice.Cancel(access.UserId);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}
