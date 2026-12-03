using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.Inventory.Infrastructure.Persistence;

namespace SmartRep.Inventory.Infrastructure;

/// <summary>تنفيذ <see cref="IInventoryDirectory"/>: أسماء المستودعات للوحدات الأخرى.</summary>
internal sealed class InventoryDirectory(InventoryDbContext db) : IInventoryDirectory
{
    // انظر WarehouseStock لصرف طلبيات الشركاء من المستودع
    public async Task<IReadOnlyList<DirectoryWarehouse>> GetWarehousesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Locations.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(l => l.CompanyId == companyId && l.Kind == LocationKind.Warehouse && l.IsActive)
            .OrderBy(l => l.Code)
            .Select(l => new DirectoryWarehouse(l.Id, l.BranchId, l.Code, l.Name, l.IsActive))
            .ToListAsync(cancellationToken);

    public Task<DirectoryWarehouse?> FindCompanyWarehouseAsync(Guid companyId, Guid warehouseId, CancellationToken cancellationToken) =>
        db.Locations.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(l => l.Id == warehouseId && l.CompanyId == companyId && l.Kind == LocationKind.Warehouse)
            .Select(l => new DirectoryWarehouse(l.Id, l.BranchId, l.Code, l.Name, l.IsActive))
            .FirstOrDefaultAsync(cancellationToken);
}
