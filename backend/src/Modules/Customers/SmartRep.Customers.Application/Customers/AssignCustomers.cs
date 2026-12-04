using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Application.Shared;
using SmartRep.Customers.Domain;
using SmartRep.Customers.Domain.Customers;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Customers;

/// <summary>
/// إسناد عميل أو أكثر لمندوب (FR-07). مع عميل واحد هو «تحويل»، ومع عدة عملاء هو «نقل محفظة»
/// (مثل انتقال مندوب لمنطقة أخرى). كل عميل يمر بنفس قواعد BR-04، والعملية كلها تنجح أو تفشل معاً.
/// </summary>
public sealed record AssignCustomersCommand(
    IReadOnlyList<Guid> CustomerIds, Guid RepId, DateOnly? EffectiveFrom, DebtResponsibility DebtResponsibility, string? Reason)
    : ICommand<int>;

internal sealed class AssignCustomersValidator : AbstractValidator<AssignCustomersCommand>
{
    public AssignCustomersValidator()
    {
        RuleFor(c => c.CustomerIds).NotEmpty().WithMessage("اختر عميلاً واحداً على الأقل.")
            .Must(ids => ids.Count <= 500).WithMessage("لا يمكن تحويل أكثر من 500 عميل في عملية واحدة.");
        RuleFor(c => c.RepId).NotEmpty().WithMessage("اختر المندوب.");
        RuleFor(c => c.DebtResponsibility).IsInEnum();
        RuleFor(c => c.Reason).MaximumLength(300);
    }
}

internal sealed class AssignCustomersHandler(ICustomersDbContext db, ICurrentUser currentUser, RepLookup reps, TimeProvider time)
    : ICommandHandler<AssignCustomersCommand, int>
{
    public async Task<Result<int>> Handle(AssignCustomersCommand command, CancellationToken cancellationToken)
    {
        var ids = command.CustomerIds.Distinct().ToList();
        var customers = await db.Customers.Include(c => c.Assignments).Where(c => ids.Contains(c.Id)).ToListAsync(cancellationToken);
        if (customers.Count != ids.Count)
        {
            return CustomersErrors.CustomerNotFound;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var effective = command.EffectiveFrom ?? DateOnly.FromDateTime(now);
        var repCache = new Dictionary<Guid, RepInfo>();

        foreach (var customer in customers)
        {
            // المندوب يجب أن يكون في فرع العميل نفسه
            if (!repCache.TryGetValue(customer.BranchId, out var rep))
            {
                var found = await reps.FindAsync(command.RepId, customer.BranchId, cancellationToken);
                if (found.IsFailure)
                {
                    return found.Error;
                }

                rep = repCache[customer.BranchId] = found.Value;
            }

            var result = customer.AssignTo(rep, effective, now, command.Reason, command.DebtResponsibility, currentUser.UserId, Actor.NameOf(currentUser));
            if (result.IsFailure)
            {
                return result.Error with { Message = $"{customer.Name}: {result.Error.Message}" };
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return customers.Count;
    }
}
