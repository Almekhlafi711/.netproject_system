using FluentValidation;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Application.Shared;
using SmartRep.Customers.Domain.Customers;
using SmartRep.Customers.Domain.Prospects;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Prospects;

public sealed record SubmitProspectCommand(
    Guid? BranchId, Guid? TerritoryId, string Name, CustomerSegment Segment,
    string? ContactPerson, string? Phone, string? City, string? Address,
    decimal? Latitude, decimal? Longitude, decimal? EstimatedMonthlyPurchases, string? Notes) : ICommand<Guid>;

internal sealed class SubmitProspectValidator : AbstractValidator<SubmitProspectCommand>
{
    public SubmitProspectValidator()
    {
        RuleFor(c => c.Name).NotEmpty().WithMessage("اسم العميل المستهدف مطلوب.").MaximumLength(200);
        RuleFor(c => c.Segment).IsInEnum();
        RuleFor(c => c.Phone).MaximumLength(30).Matches(@"^[0-9+\-\s]*$").WithMessage("رقم الهاتف يقبل الأرقام و+ و- فقط.");
        RuleFor(c => c.ContactPerson).MaximumLength(120);
        RuleFor(c => c.City).MaximumLength(80);
        RuleFor(c => c.Address).MaximumLength(300);
        RuleFor(c => c.Latitude).InclusiveBetween(-90, 90);
        RuleFor(c => c.Longitude).InclusiveBetween(-180, 180);
        RuleFor(c => c.EstimatedMonthlyPurchases).GreaterThanOrEqualTo(0);
        RuleFor(c => c.Notes).MaximumLength(1000);
    }
}

internal sealed class SubmitProspectHandler(ICustomersDbContext db, ICurrentUser currentUser, Placement placement, TimeProvider time)
    : ICommandHandler<SubmitProspectCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SubmitProspectCommand command, CancellationToken cancellationToken)
    {
        var branch = await placement.ResolveAsync(command.BranchId, command.TerritoryId, cancellationToken);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        var submitter = new RepInfo(currentUser.UserId, Actor.NameOf(currentUser), currentUser.Scope.TeamId);
        var prospect = TargetCustomer.Submit(
            branch.Value.CompanyId, branch.Value.Id, command.TerritoryId, command.Name, command.Segment,
            command.ContactPerson, command.Phone, command.City, command.Address, command.Latitude, command.Longitude,
            command.EstimatedMonthlyPurchases, command.Notes, submitter, time.GetUtcNow().UtcDateTime);

        db.TargetCustomers.Add(prospect);
        await db.SaveChangesAsync(cancellationToken);
        return prospect.Id;
    }
}
