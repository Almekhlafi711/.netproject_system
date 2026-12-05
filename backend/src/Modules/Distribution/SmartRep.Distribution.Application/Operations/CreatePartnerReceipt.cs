using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain;
using SmartRep.Distribution.Domain.Operations;
using SmartRep.Distribution.Domain.Orders;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

public sealed record AllocationRequest(Guid OrderId, decimal Amount);

public sealed record CreatePartnerReceiptCommand(Guid PartnerId, decimal Amount, string Method, string? Reference, IReadOnlyList<AllocationRequest>? Allocations) : ICommand<Guid>;

internal sealed class CreatePartnerReceiptValidator : AbstractValidator<CreatePartnerReceiptCommand>
{
    public CreatePartnerReceiptValidator()
    {
        RuleFor(c => c.Amount).GreaterThan(0);
        RuleFor(c => c.Method).Must(m => m is "Cash" or "Cheque" or "BankTransfer").WithMessage("طريقة الدفع غير معروفة.");
        RuleFor(c => c.Reference).MaximumLength(60);
    }
}

/// <summary>تحصيل من شريك: يوزَّع على طلبياته (يدوياً أو الأقدم استحقاقاً أولاً) بمطابقة كاملة (BR-08).</summary>
internal sealed class CreatePartnerReceiptHandler(
    IDistributionDbContext db, IDistributionUnitOfWork uow, PartnerProfiles partners, DistributionAccess access, DistributionClock clock)
    : ICommandHandler<CreatePartnerReceiptCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreatePartnerReceiptCommand command, CancellationToken cancellationToken)
    {
        var partner = await partners.GetAsync(command.PartnerId, clock.Today, false, cancellationToken);
        if (partner.IsFailure)
        {
            return partner.Error;
        }

        var p = partner.Value;
        return await uow.InTransactionAsync(async _ =>
        {
            var open = await db.Orders.Where(o => o.PartnerId == p.Id && o.Status == PartnerOrderStatus.Posted && o.Balance > 0).ToListAsync(cancellationToken);
            IReadOnlyList<(PartnerOrder, decimal)> allocations = command.Allocations is { Count: > 0 } manual
                ? manual.Select(a => (open.FirstOrDefault(o => o.Id == a.OrderId)!, a.Amount)).Where(a => a.Item1 is not null).ToList()
                : PartnerReceipt.AutoAllocate(open, command.Amount);
            if (allocations.Count == 0)
            {
                return DistributionErrors.NothingToAllocate;
            }

            var number = await uow.NextNumberAsync("PRC", p.BranchId, cancellationToken);
            var created = PartnerReceipt.Create(number, p, command.Amount, command.Method, command.Reference, allocations, clock.Today, access.Me);
            if (created.IsFailure)
            {
                return created.Error;
            }

            db.Receipts.Add(created.Value);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(created.Value.Id);
        }, cancellationToken);
    }
}
