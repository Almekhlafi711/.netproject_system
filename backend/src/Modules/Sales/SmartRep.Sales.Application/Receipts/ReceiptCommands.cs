using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.Sales.Domain;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Receipts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Receipts;

// ============================================================================
// التحصيل (FR-11، UC-11): المبلغ ← توزيعه على الفواتير (تلقائياً الأقدم أولاً أو يدوياً)
// ← مجموع التوزيع = المبلغ بالضبط (BR-08) ← ترحيل برقم رسمي ← تخفيض الذمة وتحديث حالة الفواتير.
// ============================================================================

public sealed record AllocationInput(Guid InvoiceId, decimal Amount);

public sealed record ReceiptResult(Guid Id, string Number);

public sealed record CreateReceiptCommand(
    Guid CustomerId, decimal Amount, PaymentMethod Method, string? Reference, IReadOnlyList<AllocationInput>? Allocations, string? Notes) : ICommand<ReceiptResult>;

internal sealed class CreateReceiptValidator : AbstractValidator<CreateReceiptCommand>
{
    public CreateReceiptValidator()
    {
        RuleFor(c => c.CustomerId).NotEmpty();
        RuleFor(c => c.Amount).GreaterThan(0).WithMessage("المبلغ أكبر من صفر.").LessThanOrEqualTo(1_000_000_000);
        RuleFor(c => c.Method).IsInEnum();
        RuleFor(c => c.Reference).NotEmpty().When(c => c.Method != PaymentMethod.Cash).WithMessage("أدخل رقم الشيك أو مرجع الحوالة.").MaximumLength(60);
        RuleFor(c => c.Notes).MaximumLength(500);
        RuleForEach(c => c.Allocations).ChildRules(a => a.RuleFor(x => x.Amount).GreaterThanOrEqualTo(0));
    }
}

internal sealed class CreateReceiptHandler(
    ISalesDbContext db, ISalesUnitOfWork uow, SalesAccess access, SalesClock clock, CustomerProfiles customers, IFieldDirectory field)
    : ICommandHandler<CreateReceiptCommand, ReceiptResult>
{
    public async Task<Result<ReceiptResult>> Handle(CreateReceiptCommand command, CancellationToken cancellationToken)
    {
        // BR-10: لا تحصيل ميداني خارج رحلة مفتوحة
        if (access.IsRep && !await field.HasOpenTripAsync(access.UserId, cancellationToken))
        {
            return SalesErrors.NoOpenTrip;
        }

        var profile = await customers.GetAsync(command.CustomerId, cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var visit = access.IsRep ? await field.GetOpenVisitAsync(access.UserId, cancellationToken) : null;
        var snapshot = CustomerProfiles.Snapshot(profile.Value);

        return await uow.InTransactionAsync(async _ =>
        {
            var open = await Receivables.OpenInvoices(db, snapshot.Id).ToListAsync(cancellationToken);
            var debt = open.Sum(i => i.Balance);
            if (debt <= 0)
            {
                return SalesErrors.NoDebt;
            }

            if (command.Amount > debt)
            {
                return SalesErrors.AmountExceedsDebt;
            }

            IReadOnlyList<(Invoice, decimal)> allocations;
            if (command.Allocations is not { Count: > 0 })
            {
                allocations = Receipt.AutoAllocate(open, command.Amount);
            }
            else
            {
                var byId = open.ToDictionary(i => i.Id);
                if (command.Allocations.Any(a => a.Amount > 0 && !byId.ContainsKey(a.InvoiceId)))
                {
                    return SalesErrors.AllocationForeignInvoice;
                }

                allocations = command.Allocations.Where(a => a.Amount > 0).Select(a => (byId[a.InvoiceId], a.Amount)).ToList();
            }

            var number = await uow.NextNumberAsync("RCP", snapshot.BranchId, cancellationToken);
            var created = Receipt.Create(
                number, snapshot, access.Seller, command.Amount, command.Method, command.Reference, allocations, clock.Today, clock.UtcNow,
                visit?.CustomerId == snapshot.Id ? visit.VisitId : null, command.Notes);
            if (created.IsFailure)
            {
                return created.Error;
            }

            db.Receipts.Add(created.Value);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(new ReceiptResult(created.Value.Id, created.Value.Number));
        }, cancellationToken);
    }
}
