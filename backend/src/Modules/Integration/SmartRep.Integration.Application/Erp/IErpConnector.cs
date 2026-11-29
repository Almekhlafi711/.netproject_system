namespace SmartRep.Integration.Application.Erp;

// ============================================================================
// عقد التكامل مع نظام ERP (FR-42، BR-21) — نمط Ports & Adapters.
// هذا هو «المنفذ» (Port): ما تحتاجه منصتنا من أي ERP. ولكل نظام فعلي «محوّل» (Adapter) ينفّذه:
// MockErpConnector للتطوير، ثم OdooConnector أو غيره لاحقاً، دون تغيير أي كود يستخدم العقد.
// ============================================================================

/// <summary>عميل كما يأتي من ERP. <see cref="ExternalId"/> هو معرّفه هناك ويُربط بمعرّفنا في ExternalIdMap.</summary>
public sealed record ErpCustomer(
    string ExternalId,
    string Code,
    string Name,
    string? Phone,
    string? Address,
    decimal CreditLimit,
    decimal? Latitude,
    decimal? Longitude,
    bool IsActive,
    DateTime ModifiedAtUtc);

public sealed record ErpProduct(
    string ExternalId,
    string Code,
    string Name,
    string Unit,
    decimal UnitCost,
    bool IsActive,
    DateTime ModifiedAtUtc);

public sealed record ErpPrice(string ProductExternalId, string PriceListCode, decimal Price, decimal MinPrice, DateTime ModifiedAtUtc);

public sealed record ErpStockBalance(string ProductExternalId, string WarehouseCode, decimal Quantity);

/// <summary>سطر في دفعة تصدير الرحلات المغلقة (فاتورة، تحصيل، مرتجع، حركة مخزون).</summary>
public sealed record ErpBatchLine(string DocumentType, string DocumentNumber, DateTime DocumentDateUtc, string? CustomerExternalId, decimal Amount);

/// <summary>
/// دفعة تصدير. <see cref="BatchId"/> ثابت لكل دفعة، فإعادة إرسالها بعد انقطاع لا تُرحَّل مرتين (BR-21).
/// </summary>
public sealed record ErpBatch(Guid BatchId, string BranchCode, DateOnly BusinessDate, IReadOnlyList<ErpBatchLine> Lines);

public sealed record ErpBatchResult(Guid BatchId, bool Accepted, bool AlreadyPosted, string? ErpReference, string? Error);

/// <summary>المنفذ: كل عمليات التكامل مع ERP. التغييرات تُسحب تزايدياً (ما تغيّر منذ آخر مزامنة فقط).</summary>
public interface IErpConnector
{
    Task<IReadOnlyList<ErpCustomer>> GetCustomersAsync(DateTime? changedSinceUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<ErpProduct>> GetProductsAsync(DateTime? changedSinceUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<ErpPrice>> GetPricesAsync(DateTime? changedSinceUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<ErpStockBalance>> GetStockBalancesAsync(string warehouseCode, CancellationToken cancellationToken);

    Task<ErpBatchResult> PostBatchAsync(ErpBatch batch, CancellationToken cancellationToken);
}
