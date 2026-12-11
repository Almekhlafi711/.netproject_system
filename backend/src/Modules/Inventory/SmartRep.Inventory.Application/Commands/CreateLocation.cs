using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Application.Shared;
using SmartRep.Inventory.Domain;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

public sealed record CreateLocationCommand(LocationKind Kind, string Code, string Name, Guid? RepId, string? PlateNumber) : ICommand<Guid>;

internal sealed class CreateLocationValidator : AbstractValidator<CreateLocationCommand>
{
    public CreateLocationValidator()
    {
        RuleFor(c => c.Kind).Must(k => k is LocationKind.Warehouse or LocationKind.Van)
            .WithMessage("يُعرَّف مستودع أو سيارة فقط؛ «فروق التحويل» ينشئه النظام للفرع.");
        RuleFor(c => c.Code).NotEmpty().MaximumLength(20).Matches("^[A-Za-z0-9-]+$").WithMessage("الرمز يقبل الحروف اللاتينية والأرقام والشرطة.");
        RuleFor(c => c.Name).NotEmpty().WithMessage("الاسم مطلوب.").MaximumLength(120);
        RuleFor(c => c.RepId).NotEmpty().When(c => c.Kind == LocationKind.Van).WithMessage("حدد مندوب السيارة.");
        RuleFor(c => c.PlateNumber).MaximumLength(20);
    }
}

internal sealed class CreateLocationHandler(IInventoryDbContext db, ICurrentUser user, IUserDirectory users) : ICommandHandler<CreateLocationCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateLocationCommand command, CancellationToken cancellationToken)
    {
        if (user.Scope.CompanyId is not { } companyId || user.Scope.BranchId is not { } branchId)
        {
            return InventoryErrors.NoCompany;
        }

        var code = command.Code.Trim().ToUpperInvariant();
        if (await db.Locations.IgnoreQueryFilters().AnyAsync(l => l.CompanyId == companyId && l.Code == code, cancellationToken))
        {
            return InventoryErrors.DuplicateCode;
        }

        StockLocation location;
        if (command.Kind == LocationKind.Van)
        {
            var found = await users.GetUsersAsync([command.RepId!.Value], cancellationToken);
            var rep = found.Count > 0 ? found[0] : null;
            if (rep is null || !rep.Roles.Contains(Roles.SalesRep) || rep.BranchId != branchId)
            {
                return InventoryErrors.NotYourVan;
            }

            location = StockLocation.Van(companyId, branchId, code, command.Name, rep.Id, rep.FullName, rep.TeamId, command.PlateNumber);
        }
        else
        {
            location = StockLocation.Warehouse(companyId, branchId, code, command.Name);
        }

        db.Locations.Add(location);
        await db.SaveChangesAsync(cancellationToken);
        return location.Id;
    }
}
