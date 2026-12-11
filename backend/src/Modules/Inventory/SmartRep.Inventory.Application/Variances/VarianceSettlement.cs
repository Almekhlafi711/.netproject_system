using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Application.Shared;
using SmartRep.Inventory.Domain;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.Inventory.Domain.Variances;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application.Variances;

/// <summary>
/// حركات تسوية فرق الاستلام (F5.5)، كلها من نوع «فرق» مستندها الحالة وبتكلفة لحظة الصرف:
/// - النقص (أي سبب): دخول بالكمية على موقع «فروق التحويل» للفرع، فلا تبقى كمية بلا موقع.
/// - الزيادة التي أكد المرسل صرفها: خروج من المصدر ودخول إلى الوجهة.
/// - الزيادة مجهولة المصدر: إثبات في الوجهة، ويتعذر إن جُهلت التكلفة أو كان على الوجهة جرد مفتوح يشملها (القرار 5).
/// يُستدعى داخل معاملة الكتابة (<see cref="IStockWrites"/>)، فإما الحركات كلها أو لا شيء. والفهرس الفريد على
/// (المستند، الموقع، الصنف) لحركات الفروق يمنع إثبات السطر مرتين ولو تكرر التنفيذ.
/// </summary>
public sealed class VarianceSettlement(IInventoryDbContext db, StockPoster poster)
{
    public async Task<Result> PostAsync(TransferVariance variance, Actor by, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var locations = await db.Locations.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(l => l.Id == variance.FromLocationId || l.Id == variance.ToLocationId)
            .ToDictionaryAsync(l => l.Id, cancellationToken);
        var from = locations[variance.FromLocationId];
        var to = locations[variance.ToLocationId];
        var doc = new DocumentRef(TransferVariance.DocumentKind, variance.Id, variance.Number);

        StockLocation? varianceLocation = null;
        foreach (var line in variance.Lines)
        {
            Result posted;
            if (line.Shortage > 0)
            {
                varianceLocation ??= await VarianceLocationAsync(variance, cancellationToken);
                posted = await poster.PostAsync(varianceLocation, line.Product, line.Shortage, MovementType.Variance, doc, by, nowUtc, cancellationToken);
            }
            else if (!line.UnknownSource)
            {
                posted = await poster.PostAsync(from, line.Product, -line.Overage, MovementType.Variance, doc, by, nowUtc, cancellationToken);
                if (posted.IsSuccess)
                {
                    posted = await poster.PostAsync(to, line.Product, line.Overage, MovementType.Variance, doc, by, nowUtc, cancellationToken);
                }
            }
            else
            {
                posted = await RecogniseUnknownSourceAsync(to, line, doc, by, nowUtc, cancellationToken);
            }

            if (posted.IsFailure)
            {
                return posted;
            }
        }

        return Result.Success();
    }

    private async Task<Result> RecogniseUnknownSourceAsync(
        StockLocation to, TransferVarianceLine line, DocumentRef doc, Actor by, DateTime nowUtc, CancellationToken cancellationToken)
    {
        if (line.UnitCost <= 0)
        {
            return Result.Failure(InventoryErrors.VarianceUnknownCost(line.ProductName));
        }

        var openCount = await db.Counts.IgnoreQueryFilters([QueryFilters.DataScope])
            .AnyAsync(c => c.LocationId == to.Id && c.Status == CountStatus.Submitted && c.Lines.Any(l => l.ProductId == line.ProductId), cancellationToken);
        if (openCount)
        {
            return Result.Failure(InventoryErrors.OpenCountOnLocation(line.ProductName));
        }

        return await poster.PostAsync(to, line.Product, line.Overage, MovementType.Variance, doc, by, nowUtc, cancellationToken);
    }

    /// <summary>موقع «فروق التحويل» للفرع، يُنشأ عند أول تسوية (وطلبان معاً يتعارضان على رمزه فيُعاد أحدهما ويجده).</summary>
    private async Task<StockLocation> VarianceLocationAsync(TransferVariance variance, CancellationToken cancellationToken)
    {
        var code = StockLocation.VarianceCode(variance.BranchId);
        var location = await db.Locations.IgnoreQueryFilters([QueryFilters.DataScope])
            .FirstOrDefaultAsync(l => l.CompanyId == variance.CompanyId && l.Code == code && l.Kind == LocationKind.Variance, cancellationToken);
        if (location is null)
        {
            location = StockLocation.TransferVariance(variance.CompanyId, variance.BranchId);
            db.Locations.Add(location);
        }

        return location;
    }
}
