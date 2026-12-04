using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Catalog.Application.Abstractions;
using SmartRep.Catalog.Domain;
using SmartRep.Catalog.Domain.PriceLists;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Catalog.Application.PriceLists;

/// <summary>
/// الحد الأدنى للسعر لأصناف في قائمة (D3.1): الشيء الوحيد في القائمة الذي تملكه المنصة، يضبطه مدير المبيعات ويُسجَّل في
/// التدقيق. ما لا يُرسل يبقى حده كما هو.
/// </summary>
public sealed record SetMinPricesCommand(Guid Id, IReadOnlyList<MinPriceInput> Prices) : ICommand;

internal sealed class SetMinPricesValidator : AbstractValidator<SetMinPricesCommand>
{
    public SetMinPricesValidator() =>
        RuleFor(c => c.Prices).NotNull().Must(p => p.Count <= 5000).WithMessage("عدد الأسطر كبير جداً.");
}

internal sealed class SetMinPricesHandler(ICatalogDbContext db) : ICommandHandler<SetMinPricesCommand>
{
    public async Task<Result> Handle(SetMinPricesCommand command, CancellationToken cancellationToken)
    {
        var list = await db.PriceLists.Include(l => l.Lines).FirstOrDefaultAsync(l => l.Id == command.Id, cancellationToken);
        if (list is null)
        {
            return Result.Failure(CatalogErrors.PriceListNotFound);
        }

        var result = list.SetMinPrices(command.Prices);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}
