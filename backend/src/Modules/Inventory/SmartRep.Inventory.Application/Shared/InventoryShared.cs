using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Domain;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application.Shared;

/// <summary>المستخدم الحالي في عمليات المخزون، وسيارته إن كان مندوباً.</summary>
public sealed class InventoryAccess(ICurrentUser currentUser, IInventoryDbContext db)
{
    public Actor Me => new(currentUser.UserId, currentUser.FullName ?? currentUser.UserName ?? "—");

    public bool IsRep => currentUser.Scope.Level == ScopeLevel.Own;

    public Task<StockLocation?> MyVanAsync(CancellationToken cancellationToken) =>
        db.Locations.FirstOrDefaultAsync(l => l.Kind == LocationKind.Van && l.RepId == currentUser.UserId && l.IsActive, cancellationToken);

    /// <summary>
    /// من يحق له تأكيد الاستلام: مندوب السيارة الوجهة نفسه، أو أمين المستودع/الإدارة إن كانت الوجهة مستودعاً.
    /// </summary>
    public bool CanReceiveInto(StockLocation to) => to.Kind == LocationKind.Van
        ? to.RepId == currentUser.UserId
        : currentUser.Scope.Level is ScopeLevel.Warehouse or ScopeLevel.Branch or ScopeLevel.Company;
}

/// <summary>
/// ترحيل الحركات: يجلب الرصيد (أو ينشئه) ويرحّل الحركة عبر <see cref="StockLedger"/>،
/// مع ذاكرة للأرصدة داخل العملية الواحدة حتى لا يُقرأ الرصيد نفسه مرتين في مستند متعدد الأسطر.
/// </summary>
public sealed class StockPoster(IInventoryDbContext db)
{
    private readonly Dictionary<(Guid, Guid), StockBalance> _cache = [];

    public async Task<StockBalance> BalanceAsync(StockLocation location, Guid productId, CancellationToken cancellationToken)
    {
        if (_cache.TryGetValue((location.Id, productId), out var cached))
        {
            return cached;
        }

        var balance = await db.Balances.IgnoreQueryFilters([SmartRep.Application.Abstractions.Data.QueryFilters.DataScope])
            .FirstOrDefaultAsync(b => b.LocationId == location.Id && b.ProductId == productId, cancellationToken);
        if (balance is null)
        {
            balance = StockBalance.Empty(location, productId);
            db.Balances.Add(balance);
        }

        _cache[(location.Id, productId)] = balance;
        return balance;
    }

    public async Task<Result> PostAsync(
        StockLocation location, ProductRef product, decimal quantity, MovementType type, DocumentRef doc, Actor by, DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var balance = await BalanceAsync(location, product.Id, cancellationToken);
        var posted = StockLedger.Post(location, balance, product, quantity, type, doc, nowUtc, by.Id, by.Name);
        if (posted.IsFailure)
        {
            return Result.Failure(posted.Error);
        }

        db.Movements.Add(posted.Value);
        return Result.Success();
    }

    /// <summary>
    /// تسوية فرق الاستلام (F5.5، D5.7): ما صُرف ولم يُستلم يُرحَّل على موقع «فروق التحويل» في فرع التحويل باسم المسؤول عنه،
    /// فمجموع حركات التحويل صفر (الخارج = المستلم + الفرق)، ولا كمية بلا مالك. الموقع يُنشأ للفرع عند أول فرق.
    /// </summary>
    public async Task<Result> PostVarianceAsync(StockTransfer transfer, Actor by, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var code = StockLocation.TransferVarianceCode(transfer.BranchId);
        var location = await db.Locations.IgnoreQueryFilters([SmartRep.Application.Abstractions.Data.QueryFilters.DataScope])
            .FirstOrDefaultAsync(l => l.CompanyId == transfer.CompanyId && l.Code == code, cancellationToken);
        if (location is null)
        {
            location = StockLocation.TransferVariance(transfer.CompanyId, transfer.BranchId);
            db.Locations.Add(location);
        }

        var doc = new DocumentRef(transfer.Kind.ToString(), transfer.Id, transfer.Number);
        foreach (var (product, qty) in transfer.VarianceLines)
        {
            var balance = await BalanceAsync(location, product.Id, cancellationToken);
            var posted = StockLedger.Post(
                location, balance, product, qty, MovementType.Variance, doc, nowUtc, by.Id, by.Name, transfer.ResponsibleId, transfer.ResponsibleName);
            if (posted.IsFailure)
            {
                return Result.Failure(posted.Error);
            }

            db.Movements.Add(posted.Value);
        }

        return Result.Success();
    }
}

/// <summary>تحويل أسطر الإدخال إلى أصناف بتكلفتها المعيارية الحالية من دليل المنتجات.</summary>
public sealed class ProductResolver(ICatalogDirectory catalog)
{
    public async Task<Result<IReadOnlyList<(ProductRef Product, decimal Quantity)>>> ResolveAsync(IReadOnlyCollection<QtyLine> lines, CancellationToken cancellationToken)
    {
        var valid = lines.Where(l => l.Quantity > 0).ToList();
        if (valid.Count == 0)
        {
            return InventoryErrors.EmptyLines;
        }

        if (valid.Select(l => l.ProductId).Distinct().Count() != valid.Count)
        {
            return InventoryErrors.DuplicateLines;
        }

        var products = (await catalog.GetProductsAsync(valid.Select(l => l.ProductId).ToList(), cancellationToken)).ToDictionary(p => p.Id);
        if (valid.Any(l => !products.TryGetValue(l.ProductId, out var p) || !p.IsActive))
        {
            return InventoryErrors.UnknownProducts;
        }

        return valid.Select(l =>
        {
            var p = products[l.ProductId];
            return (new ProductRef(p.Id, p.Code, p.Name, p.StandardCost), l.Quantity);
        }).ToList();
    }
}
