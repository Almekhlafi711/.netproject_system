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

/// <summary>
/// كتابة الرصيد (F5.4): العملية كلها في معاملة واحدة، فالرقم الرسمي والحركات والرصيد تُحفظ معاً أو لا يُحفظ شيء. وإن
/// عدّل طلب آخر سطر الرصيد نفسه بين القراءة والحفظ (أو أنشأه في اللحظة نفسها)، تُعاد العملية كاملة بآخر رصيد مثبت حتى
/// ثلاث مرات، فتنجح أو تُرفض برصيد غير كافٍ، لا بتعارض (409).
/// </summary>
public interface IStockWrites
{
    Task<TResult> RunAsync<TResult>(Func<Task<TResult>> work, CancellationToken cancellationToken)
        where TResult : SmartRep.SharedKernel.Results.Result;
}
