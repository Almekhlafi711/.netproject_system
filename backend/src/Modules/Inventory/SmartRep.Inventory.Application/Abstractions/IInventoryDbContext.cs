using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.Inventory.Domain.Variances;

namespace SmartRep.Inventory.Application.Abstractions;

/// <summary>جداول وحدة المخزون. كل الاستعلامات تمر بمرشح النطاق (المندوب يرى سيارته فقط...).</summary>
public interface IInventoryDbContext : IUnitOfWork
{
    DbSet<StockLocation> Locations { get; }

    DbSet<StockMovement> Movements { get; }

    DbSet<StockBalance> Balances { get; }

    DbSet<StockTransfer> Transfers { get; }

    DbSet<StockRequest> Requests { get; }

    DbSet<StockCount> Counts { get; }

    /// <summary>حالات فروق الاستلام (F5.5).</summary>
    DbSet<TransferVariance> Variances { get; }
}
