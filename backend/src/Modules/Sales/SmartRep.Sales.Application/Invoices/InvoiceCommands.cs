using System.Data.Common;
using System.Globalization;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Data;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.Sales.Domain;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Receipts;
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

public sealed record CreateInvoiceCommand(Guid CustomerId, PaymentType PaymentType, IReadOnlyList<SaleLineInput> Lines, string? Notes) : ICommand<InvoiceResult>;

internal sealed class CreateInvoiceValidator : AbstractValidator<CreateInvoiceCommand>
{
    public CreateInvoiceValidator()
    {
        RuleFor(c => c.CustomerId).NotEmpty();
        RuleFor(c => c.PaymentType).IsInEnum();
        RuleFor(c => c.Lines).SetValidator(new SaleLinesValidator());
        RuleFor(c => c.Notes).MaximumLength(500);
    }
}

internal sealed class CreateInvoiceHandler(
    ISalesDbContext db,
    ISalesUnitOfWork uow,
    SalesAccess access,
    SalesClock clock,
    CustomerProfiles customers,
    InvoicePricer pricer,
    IVanStock van,
    IFieldDirectory field,
    IPolicyProvider policies,
    IApprovalService approvals) : ICommandHandler<CreateInvoiceCommand, InvoiceResult>
{
    public async Task<Result<InvoiceResult>> Handle(CreateInvoiceCommand command, CancellationToken cancellationToken)
    {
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

        var priced = await pricer.PriceAsync(profile.Value.PriceListId, command.Lines, clock.Today, cancellationToken);
        if (priced.IsFailure)
        {
            return priced.Error;
        }

        // فحص مبكر برسالة واضحة؛ والترحيل يعيد الفحص داخل المعاملة (قد تتغير الأرصدة بين اللحظتين)
        var stock = await van.GetBalancesAsync(access.UserId, cancellationToken);
        foreach (var line in priced.Value.Lines)
        {
            var available = stock.GetValueOrDefault(line.Product.ProductId);
            if (line.Quantity > available)
            {
                return SalesErrors.InsufficientVanStock(line.Product.Name, available, line.Quantity);
            }
        }

        var maxDiscount = await policies.GetDecimalAsync(PolicyKeys.RepMaxDiscountPercent, 5, cancellationToken);
        var snapshot = CustomerProfiles.Snapshot(profile.Value);
        var list = priced.Value.List;
        ApprovalSubmission? submission = null;

        var result = await uow.InTransactionAsync(async transaction =>
        {
            var openBalance = await Receivables.BalanceAsync(db, snapshot.Id, cancellationToken);
            var created = Invoice.Create(
                snapshot, access.Seller, command.PaymentType, priced.Value.Lines, (list.Id, list.Name), openBalance, maxDiscount,
                visit.VisitId, visit.TripId, clock.Today, command.Notes);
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
                submission = InvoiceApproval.Submission(invoice, openBalance, maxDiscount);
            }

            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(new InvoiceResult(invoice.Id, invoice.Number, invoice.Status, invoice.ApprovalReasons, receiptId));
        }, cancellationToken);

        // BR-06 + FR-38: الفاتورة الموقوفة تدخل دورة الاعتماد (المستوى بحسب مبلغ التجاوز)
        if (result.IsSuccess && submission is not null)
        {
            await approvals.SubmitAsync(submission, cancellationToken);
        }

        return result;
    }
}

/// <summary>بيانات طلب اعتماد الفاتورة: المبلغ الحاكم هو قيمة التجاوز (فوق الحد) أو قيمة الخصم، أيهما أكبر.</summary>
internal static class InvoiceApproval
{
    public static ApprovalSubmission Submission(Invoice invoice, decimal openBalance, decimal maxDiscount)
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

        return new ApprovalSubmission(
            ApprovalTypes.SalesInvoice, invoice.Id, $"فاتورة {(invoice.PaymentType == PaymentType.Credit ? "آجلة" : "نقدية")} — {invoice.CustomerName}", null,
            string.Join("، ", reasons), amount, invoice.Total, invoice.CompanyId, invoice.BranchId, invoice.TeamId, invoice.RepId, invoice.RepName);
    }
}

/// <summary>
/// أثر قرار الاعتماد على الفاتورة: الاعتماد النهائي يرحّلها برقم رسمي ويخصم مخزون السيارة (بالمعتمِد الأخير)،
/// والرفض أو الإعادة يلغيها دون أثر.
/// </summary>
public sealed class InvoiceApprovalEffect(ISalesDbContext db, ISalesUnitOfWork uow, SalesClock clock, IVanStock van) : IApprovalEffect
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

            var rejected = invoice.Reject(approver, outcome.Note ?? "رُفضت", clock.UtcNow);
            if (rejected.IsSuccess)
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            return rejected;
        }

        var posted = await uow.InTransactionAsync(async transaction =>
        {
            var invoice = await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == outcome.SourceId, cancellationToken);
            if (invoice is null)
            {
                return SalesErrors.InvoiceNotFound;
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

internal sealed class CancelInvoiceHandler(ISalesDbContext db, SalesAccess access, IApprovalService approvals) : ICommandHandler<CancelInvoiceCommand>
{
    public async Task<Result> Handle(CancelInvoiceCommand command, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.Id == command.Id, cancellationToken);
        if (invoice is null)
        {
            return Result.Failure(SalesErrors.InvoiceNotFound);
        }

        var result = invoice.Cancel(access.UserId);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
            await approvals.CancelAsync(ApprovalTypes.SalesInvoice, invoice.Id, cancellationToken);
        }

        return result;
    }
}
