using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Inventory.Application.Shared;
using SmartRep.Inventory.Domain;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.Inventory.Infrastructure.Persistence;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Infrastructure;

/// <summary>
/// تنفيذ عقد <see cref="IVanStock"/>: حركات البيع والمرتجع على سيارة المندوب.
///
/// كيف تتحقق الذرية بين وحدتين لكل منهما DbContext مستقل؟ الوحدتان في قاعدة واحدة (بمخططين sales و inv)،
/// فنربط سياق المخزون باتصال معاملة المبيعات نفسها ونستخدم معاملتها، فيُحفظ كل شيء أو لا يُحفظ شيء،
/// دون معاملات موزعة (MSDTC) ودون تعويضات لاحقة.
/// </summary>
internal sealed class VanStock(InventoryDbContext db, TimeProvider time) : IVanStock
{
    public async Task<IReadOnlyDictionary<Guid, decimal>> GetBalancesAsync(Guid repId, CancellationToken cancellationToken)
    {
        var van = await VanOf(repId).Select(l => (Guid?)l.Id).FirstOrDefaultAsync(cancellationToken);
        if (van is null)
        {
            return new Dictionary<Guid, decimal>();
        }

        return await db.Balances.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(b => b.LocationId == van)
            .ToDictionaryAsync(b => b.ProductId, b => b.Quantity, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, decimal>> GetBalancesAsync(Guid repId, DbTransaction transaction, CancellationToken cancellationToken)
    {
        await EnlistAsync(transaction, cancellationToken);
        return await GetBalancesAsync(repId, cancellationToken);
    }

    public async Task<Result> PostAsync(VanStockPosting posting, DbTransaction transaction, CancellationToken cancellationToken)
    {
        await EnlistAsync(transaction, cancellationToken);

        var van = await VanOf(posting.RepId).FirstOrDefaultAsync(cancellationToken);
        if (van is null)
        {
            return Result.Failure(InventoryErrors.NoVan);
        }

        var poster = new StockPoster(db);
        var doc = new DocumentRef(posting.DocumentKind, posting.DocumentId, posting.DocumentNumber);
        var by = new Actor(posting.ById, posting.ByName);
        var now = time.GetUtcNow().UtcDateTime;
        var type = posting.Kind == VanMovementKind.Sale ? MovementType.Sale : MovementType.Return;

        foreach (var line in posting.Lines.Where(l => l.Quantity != 0))
        {
            var quantity = posting.Kind == VanMovementKind.Sale ? -Math.Abs(line.Quantity) : Math.Abs(line.Quantity);
            var posted = await poster.PostAsync(
                van, new ProductRef(line.ProductId, line.Code, line.Name, line.UnitCost), quantity, type, doc, by, now, cancellationToken);
            if (posted.IsFailure)
            {
                return posted;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// يربط سياق المخزون باتصال معاملة المبيعات ومعاملتها. إعادة المحاولة عند تعارض أو خطأ عابر تفتح معاملة جديدة
    /// على الاتصال نفسه، فنعيد الربط في كل استدعاء ونبدأ بمتتبع نظيف.
    /// </summary>
    private async Task EnlistAsync(DbTransaction transaction, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        if (db.Database.GetDbConnection() != transaction.Connection)
        {
            db.Database.SetDbConnection(transaction.Connection, contextOwnsConnection: false);
        }

        var current = db.Database.CurrentTransaction?.GetDbTransaction();
        if (current == transaction)
        {
            return;
        }

        if (current is not null)
        {
            // معاملة محاولة سابقة انتهت: نفكّ ارتباط السياق بها دون التخلص منها (تملكها وحدة المبيعات)
            await db.Database.UseTransactionAsync(null, cancellationToken);
        }

        await db.Database.UseTransactionAsync(transaction, cancellationToken);
    }

    private IQueryable<StockLocation> VanOf(Guid repId) =>
        db.Locations.IgnoreQueryFilters([QueryFilters.DataScope]).Where(l => l.Kind == LocationKind.Van && l.RepId == repId && l.IsActive);
}
