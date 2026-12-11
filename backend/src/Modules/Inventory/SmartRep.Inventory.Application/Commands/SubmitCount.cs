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

/// <summary>جرد أعمى: المندوب يرسل ما عدّه فقط، والخادم يلتقط رصيد النظام لحظة التسليم.</summary>
public sealed record SubmitCountCommand(Guid? LocationId, IReadOnlyList<QtyLine> Lines, string? Notes) : ICommand<Guid>;

internal sealed class SubmitCountHandler(
    IInventoryDbContext db, InventoryAccess access, ICatalogDirectory catalog, IDocumentNumbers numbers, TimeProvider time)
    : ICommandHandler<SubmitCountCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SubmitCountCommand command, CancellationToken cancellationToken)
    {
        var location = access.IsRep
            ? await access.MyVanAsync(cancellationToken)
            : await db.Locations.FirstOrDefaultAsync(l => l.Id == command.LocationId, cancellationToken);
        if (location is null)
        {
            return access.IsRep ? InventoryErrors.NoVan : InventoryErrors.LocationNotFound;
        }

        if (location.Kind == LocationKind.Variance)
        {
            return InventoryErrors.VarianceLocationLocked;
        }

        if (await db.Counts.AnyAsync(c => c.LocationId == location.Id && c.Status == CountStatus.Submitted, cancellationToken))
        {
            return InventoryErrors.PendingCountExists;
        }

        // كل صنف له رصيد في الموقع يدخل الجرد (غير المعدود = صفر)، مع ما عُدّ من أصناف أخرى
        var balances = await db.Balances.AsNoTracking().Where(b => b.LocationId == location.Id && b.Quantity != 0)
            .ToDictionaryAsync(b => b.ProductId, b => b.Quantity, cancellationToken);
        var counted = command.Lines.GroupBy(l => l.ProductId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
        var ids = balances.Keys.Union(counted.Keys).ToList();
        var products = (await catalog.GetProductsAsync(ids, cancellationToken)).ToDictionary(p => p.Id);
        if (ids.Any(id => !products.ContainsKey(id)))
        {
            return InventoryErrors.UnknownProducts;
        }

        var lines = ids.Select(id =>
        {
            var p = products[id];
            return (new ProductRef(p.Id, p.Code, p.Name, p.StandardCost), balances.GetValueOrDefault(id), counted.GetValueOrDefault(id));
        }).ToList();

        var number = await numbers.NextAsync("CNT", location.BranchId, cancellationToken);
        var count = StockCount.Submit(number, location, lines, access.Me, time.GetUtcNow().UtcDateTime, command.Notes);
        db.Counts.Add(count);
        await db.SaveChangesAsync(cancellationToken);
        return count.Id;
    }
}
