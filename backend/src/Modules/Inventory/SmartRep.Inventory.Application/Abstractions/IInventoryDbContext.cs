using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;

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
}

/// <summary>أرقام مستندات المخزون الرسمية (مثل TRF-HQ-2026-000012) من الخادم.</summary>
public interface IDocumentNumbers
{
    Task<string> NextAsync(string documentType, Guid branchId, CancellationToken cancellationToken);
}
