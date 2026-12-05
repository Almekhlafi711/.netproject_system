using FluentValidation;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain.Operations;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

public sealed record RecordCampaignCommand(Guid PartnerId, string Name, DateOnly Start, DateOnly End, decimal Cost, string? Description) : ICommand<Guid>;

internal sealed class RecordCampaignValidator : AbstractValidator<RecordCampaignCommand>
{
    public RecordCampaignValidator()
    {
        RuleFor(c => c.Name).NotEmpty().WithMessage("اسم الحملة مطلوب.").MaximumLength(150);
        RuleFor(c => c.Cost).GreaterThan(0);
        RuleFor(c => c.Description).MaximumLength(500);
    }
}

/// <summary>حملة ترويجية في منطقة الشريك: تكلفتها تُوزَّع على أيام الحملة على مركز ربحيته.</summary>
internal sealed class RecordCampaignHandler(
    IDistributionDbContext db, IDistributionUnitOfWork uow, PartnerProfiles partners, DistributionAccess access, DistributionClock clock)
    : ICommandHandler<RecordCampaignCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RecordCampaignCommand command, CancellationToken cancellationToken)
    {
        var partner = await partners.GetAsync(command.PartnerId, clock.Today, false, cancellationToken);
        if (partner.IsFailure)
        {
            return partner.Error;
        }

        return await uow.InTransactionAsync(async _ =>
        {
            var number = await uow.NextNumberAsync("PRM", partner.Value.BranchId, cancellationToken);
            var created = PromoCampaign.Create(number, partner.Value, command.Name, command.Start, command.End, command.Cost, command.Description, access.Me);
            if (created.IsFailure)
            {
                return created.Error;
            }

            db.Campaigns.Add(created.Value);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(created.Value.Id);
        }, cancellationToken);
    }
}
