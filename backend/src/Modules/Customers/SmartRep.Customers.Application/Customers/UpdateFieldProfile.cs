using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Application.Shared;
using SmartRep.Customers.Domain;
using SmartRep.Customers.Domain.Customers;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Customers;

/// <summary>
/// الحقول المحلية للعميل (D3.5، ADR-0009): الشريحة، والمنطقة (من فرعه)، ومن يُسأل عنه، والموقع المؤكد ونطاقه الجغرافي (BR-11)،
/// والملاحظات. كل ما عداها من الـ ERP ولا يُعدَّل هنا.
/// </summary>
public sealed record UpdateFieldProfileCommand(
    Guid Id, CustomerSegment Segment, Guid? TerritoryId, string? ContactPerson, decimal? Latitude, decimal? Longitude,
    int? GeofenceMeters, string? Notes) : ICommand;

internal sealed class UpdateFieldProfileValidator : AbstractValidator<UpdateFieldProfileCommand>
{
    public UpdateFieldProfileValidator()
    {
        RuleFor(p => p.Segment).IsInEnum();
        RuleFor(p => p.ContactPerson).MaximumLength(120);
        RuleFor(p => p.Latitude).InclusiveBetween(-90, 90).WithMessage("خط العرض بين -90 و90.");
        RuleFor(p => p.Longitude).InclusiveBetween(-180, 180).WithMessage("خط الطول بين -180 و180.");
        RuleFor(p => p).Must(p => p.Latitude.HasValue == p.Longitude.HasValue).WithMessage("أدخل خطي العرض والطول معاً.");
        RuleFor(p => p.GeofenceMeters).InclusiveBetween(20, 2000).WithMessage("نصف قطر النطاق بين 20 و2000 متر.");
        RuleFor(p => p.Notes).MaximumLength(1000);
    }
}

internal sealed class UpdateFieldProfileHandler(ICustomersDbContext db, Placement placement) : ICommandHandler<UpdateFieldProfileCommand>
{
    public async Task<Result> Handle(UpdateFieldProfileCommand command, CancellationToken cancellationToken)
    {
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (customer is null)
        {
            return Result.Failure(CustomersErrors.CustomerNotFound);
        }

        // المنطقة من فرع العميل نفسه
        var branch = await placement.ResolveAsync(customer.BranchId, command.TerritoryId, cancellationToken);
        if (branch.IsFailure)
        {
            return Result.Failure(branch.Error);
        }

        var updated = customer.UpdateFieldProfile(new CustomerFieldProfile(
            command.Segment, command.TerritoryId, command.ContactPerson, command.Latitude, command.Longitude, command.GeofenceMeters, command.Notes));
        if (updated.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return updated;
    }
}
