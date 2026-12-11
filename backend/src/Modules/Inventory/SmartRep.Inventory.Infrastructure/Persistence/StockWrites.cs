using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Application.Shared;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Infrastructure.Persistence;

/// <summary>
/// تنفيذ <see cref="IStockWrites"/> بـ <see cref="ConflictRetry"/>. التكرار في فهرس «رصيد واحد لكل صنف في كل موقع» يعني
/// أن طلباً آخر أنشأ سطر الرصيد في اللحظة نفسها، فتُعاد العملية وتجده.
/// </summary>
internal sealed class StockWrites(InventoryDbContext db, StockPoster poster) : IStockWrites
{
    private const string BalanceIndex = "IX_Balances_LocationId_ProductId";

    /// <summary>موقع «فروق التحويل» للفرع يُنشأ عند أول تسوية؛ تسويتان معاً تتعارضان على رمزه فتُعاد إحداهما وتجده.</summary>
    private const string LocationCodeIndex = "IX_Locations_CompanyId_Code";

    public Task<TResult> RunAsync<TResult>(Func<Task<TResult>> work, CancellationToken cancellationToken)
        where TResult : Result =>
        ConflictRetry.InTransactionAsync(
            db,
            _ =>
            {
                poster.Reset();
                return work();
            },
            cancellationToken,
            BalanceIndex,
            LocationCodeIndex);
}
