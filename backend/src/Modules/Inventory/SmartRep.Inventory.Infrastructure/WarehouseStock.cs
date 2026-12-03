using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Inventory.Application.Shared;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.Inventory.Infrastructure.Persistence;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Infrastructure;

/// <summary>
/// تنفيذ <see cref="IWarehouseStock"/>: صرف طلبيات الموزعين والوكلاء من المستودع واستلام مرتجعاتهم السليمة،
/// ضمن معاملة مستند التوزيع نفسها (مثل <see cref="VanStock"/> مع المبيعات الميدانية).
/// </summary>
internal sealed class WarehouseStock(InventoryDbContext db, TimeProvider time) : IWarehouseStock
{
    public async Task<DirectoryWarehouse?> GetBranchWarehouseAsync(Guid branchId, CancellationToken cancellationToken) =>
        await db.Locations.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(l => l.BranchId == branchId && l.Kind == LocationKind.Warehouse && l.IsActive)
            .OrderBy(l => l.Code)
            .Select(l => new DirectoryWarehouse(l.Id, l.BranchId, l.Code, l.Name, l.IsActive))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, decimal>> GetBalancesAsync(Guid warehouseId, CancellationToken cancellationToken) =>
        await db.Balances.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(b => b.LocationId == warehouseId)
            .ToDictionaryAsync(b => b.ProductId, b => b.Quantity, cancellationToken);

    public async Task<Result> PostAsync(WarehouseStockPosting posting, DbTransaction transaction, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        if (db.Database.GetDbConnection() != transaction.Connection)
        {
            db.Database.SetDbConnection(transaction.Connection, contextOwnsConnection: false);
        }

        await db.Database.UseTransactionAsync(transaction, cancellationToken);

        var warehouse = await db.Locations.IgnoreQueryFilters([QueryFilters.DataScope])
            .FirstOrDefaultAsync(l => l.Id == posting.WarehouseId && l.Kind == LocationKind.Warehouse, cancellationToken);
        if (warehouse is null)
        {
            return Result.Failure(Domain.InventoryErrors.LocationNotFound);
        }

        var poster = new StockPoster(db);
        var doc = new DocumentRef(posting.DocumentKind, posting.DocumentId, posting.DocumentNumber);
        var by = new Actor(posting.ById, posting.ByName);
        var now = time.GetUtcNow().UtcDateTime;
        foreach (var line in posting.Lines.Where(l => l.Quantity != 0))
        {
            var quantity = posting.Issue ? -Math.Abs(line.Quantity) : Math.Abs(line.Quantity);
            var posted = await poster.PostAsync(
                warehouse, new ProductRef(line.ProductId, line.Code, line.Name, line.UnitCost), quantity,
                posting.Issue ? MovementType.Sale : MovementType.Return, doc, by, now, cancellationToken);
            if (posted.IsFailure)
            {
                return posted;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
