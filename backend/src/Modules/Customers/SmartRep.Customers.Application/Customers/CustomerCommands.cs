using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Application.Shared;
using SmartRep.Customers.Domain;
using SmartRep.Customers.Domain.Customers;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Customers;

// ============================================================================
// أوامر العملاء: إنشاء، تعديل البيانات، الشروط الائتمانية، الإيقاف، الإسناد والتحويل.
// لا يوجد أمر حذف: العميل يُوقف فقط ويبقى تاريخه (القسم 3.8.5).
// ============================================================================

/// <summary>حقول ملف العميل المشتركة بين الإنشاء والتعديل.</summary>
public sealed record CustomerProfileInput(
    string Name, string? LegalName, CustomerSegment Segment, Guid? TerritoryId,
    string? ContactPerson, string? Phone, string? City, string? Address,
    decimal? Latitude, decimal? Longitude, int? GeofenceMeters,
    string? TaxNumber, string? CommercialRegister, string? Notes)
{
    public CustomerProfile ToProfile() => new(
        Name, LegalName, Segment, TerritoryId, ContactPerson, Phone, City, Address,
        Latitude, Longitude, GeofenceMeters, TaxNumber, CommercialRegister, Notes);
}

internal sealed class CustomerProfileValidator : AbstractValidator<CustomerProfileInput>
{
    public CustomerProfileValidator()
    {
        RuleFor(p => p.Name).NotEmpty().WithMessage("اسم العميل مطلوب.").MaximumLength(200);
        RuleFor(p => p.LegalName).MaximumLength(200);
        RuleFor(p => p.Segment).IsInEnum();
        RuleFor(p => p.ContactPerson).MaximumLength(120);
        RuleFor(p => p.Phone).MaximumLength(30).Matches(@"^[0-9+\-\s]*$").WithMessage("رقم الهاتف يقبل الأرقام و+ و- فقط.");
        RuleFor(p => p.City).MaximumLength(80);
        RuleFor(p => p.Address).MaximumLength(300);
        RuleFor(p => p.Latitude).InclusiveBetween(-90, 90).WithMessage("خط العرض بين -90 و90.");
        RuleFor(p => p.Longitude).InclusiveBetween(-180, 180).WithMessage("خط الطول بين -180 و180.");
        RuleFor(p => p).Must(p => p.Latitude.HasValue == p.Longitude.HasValue).WithMessage("أدخل خطي العرض والطول معاً.");
        RuleFor(p => p.GeofenceMeters).InclusiveBetween(20, 2000).WithMessage("نصف قطر النطاق بين 20 و2000 متر.");
        RuleFor(p => p.TaxNumber).MaximumLength(50);
        RuleFor(p => p.CommercialRegister).MaximumLength(50);
        RuleFor(p => p.Notes).MaximumLength(1000);
    }
}

internal static class TermsRules
{
    public const decimal MaxCredit = 1_000_000_000;
}

// ---------------------------------------------------------------------------

public sealed record CreateCustomerCommand(
    Guid? BranchId, CustomerProfileInput Profile, decimal CreditLimit, int PaymentTermDays, Guid? PriceListId, Guid? RepId)
    : ICommand<Guid>;

internal sealed class CreateCustomerValidator : AbstractValidator<CreateCustomerCommand>
{
    public CreateCustomerValidator()
    {
        RuleFor(c => c.Profile).NotNull().SetValidator(new CustomerProfileValidator());
        RuleFor(c => c.CreditLimit).InclusiveBetween(0, TermsRules.MaxCredit).WithMessage("الحد الائتماني لا يكون سالباً.");
        RuleFor(c => c.PaymentTermDays).InclusiveBetween(0, 365).WithMessage("أجل السداد بين 0 و365 يوماً.");
    }
}

internal sealed class CreateCustomerHandler(
    ICustomersDbContext db, ICurrentUser currentUser, Placement placement, RepLookup reps,
    ICatalogDirectory catalog, ICodeGenerator codes, TimeProvider time) : ICommandHandler<CreateCustomerCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateCustomerCommand command, CancellationToken cancellationToken)
    {
        var branch = await placement.ResolveAsync(command.BranchId, command.Profile.TerritoryId, cancellationToken);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        if (command.PriceListId is { } priceListId && await catalog.GetPriceListAsync(priceListId, cancellationToken) is not { IsActive: true })
        {
            return CustomersErrors.PriceListNotFound;
        }

        RepInfo? rep = null;
        if (command.RepId is { } repId)
        {
            var found = await reps.FindAsync(repId, branch.Value.Id, cancellationToken);
            if (found.IsFailure)
            {
                return found.Error;
            }

            rep = found.Value;
        }

        var code = await codes.NextAsync(branch.Value.CompanyId, "C", 5, cancellationToken);
        var customer = Customer.Create(branch.Value.CompanyId, branch.Value.Id, code, command.Profile.ToProfile(),
            command.CreditLimit, command.PaymentTermDays, command.PriceListId);

        if (rep is not null)
        {
            var now = time.GetUtcNow().UtcDateTime;
            var assigned = customer.AssignTo(rep, DateOnly.FromDateTime(now), now, "إسناد عند فتح الملف",
                DebtResponsibility.PreviousRep, currentUser.UserId, Actor.NameOf(currentUser));
            if (assigned.IsFailure)
            {
                return assigned.Error;
            }
        }

        db.Customers.Add(customer);
        await db.SaveChangesAsync(cancellationToken);
        return customer.Id;
    }
}

public sealed record UpdateCustomerCommand(Guid Id, CustomerProfileInput Profile) : ICommand;

internal sealed class UpdateCustomerValidator : AbstractValidator<UpdateCustomerCommand>
{
    public UpdateCustomerValidator() => RuleFor(c => c.Profile).NotNull().SetValidator(new CustomerProfileValidator());
}

internal sealed class UpdateCustomerHandler(ICustomersDbContext db, Placement placement) : ICommandHandler<UpdateCustomerCommand>
{
    public async Task<Result> Handle(UpdateCustomerCommand command, CancellationToken cancellationToken)
    {
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (customer is null)
        {
            return Result.Failure(CustomersErrors.CustomerNotFound);
        }

        var branch = await placement.ResolveAsync(customer.BranchId, command.Profile.TerritoryId, cancellationToken);
        if (branch.IsFailure)
        {
            return Result.Failure(branch.Error);
        }

        customer.Update(command.Profile.ToProfile());
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>الشروط الائتمانية أمر مستقل: تغييرها حساس ويظهر في سجل التدقيق منفصلاً عن تعديل البيانات.</summary>
public sealed record UpdateCreditTermsCommand(Guid Id, decimal CreditLimit, int PaymentTermDays, Guid? PriceListId) : ICommand;

internal sealed class UpdateCreditTermsValidator : AbstractValidator<UpdateCreditTermsCommand>
{
    public UpdateCreditTermsValidator()
    {
        RuleFor(c => c.CreditLimit).InclusiveBetween(0, TermsRules.MaxCredit).WithMessage("الحد الائتماني لا يكون سالباً.");
        RuleFor(c => c.PaymentTermDays).InclusiveBetween(0, 365).WithMessage("أجل السداد بين 0 و365 يوماً.");
    }
}

internal sealed class UpdateCreditTermsHandler(ICustomersDbContext db, ICatalogDirectory catalog) : ICommandHandler<UpdateCreditTermsCommand>
{
    public async Task<Result> Handle(UpdateCreditTermsCommand command, CancellationToken cancellationToken)
    {
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (customer is null)
        {
            return Result.Failure(CustomersErrors.CustomerNotFound);
        }

        if (command.PriceListId is { } priceListId && await catalog.GetPriceListAsync(priceListId, cancellationToken) is not { IsActive: true })
        {
            return Result.Failure(CustomersErrors.PriceListNotFound);
        }

        customer.SetCommercialTerms(command.CreditLimit, command.PaymentTermDays, command.PriceListId);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record SetCustomerStatusCommand(Guid Id, CustomerStatus Status, string? Reason) : ICommand;

internal sealed class SetCustomerStatusHandler(ICustomersDbContext db) : ICommandHandler<SetCustomerStatusCommand>
{
    public async Task<Result> Handle(SetCustomerStatusCommand command, CancellationToken cancellationToken)
    {
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (customer is null)
        {
            return Result.Failure(CustomersErrors.CustomerNotFound);
        }

        var result = command.Status == CustomerStatus.Suspended ? customer.Suspend(command.Reason ?? string.Empty) : customer.Reactivate();
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

// ---------------------------------------------------------------------------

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
