using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Catalog.Application.Abstractions;
using SmartRep.Catalog.Application.Products;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Catalog.Application.PriceLists;

/// <summary>قائمة أسعار من الـ ERP بمصدرها وآخر مزامنة؛ متوسط هامشها لمن يرى التكلفة فقط.</summary>
public sealed record PriceListResponse(
    Guid Id, string Code, string Name, string Currency, DateOnly ValidFrom, DateOnly? ValidTo,
    bool IsDefault, bool IsActive, bool IsCurrent, int LinesCount, decimal? AverageMargin, string? SourceSystem, DateTime? SyncedAtUtc);

internal static class Today
{
    public static DateOnly Of(TimeProvider time) => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
}

public sealed record GetPriceListsQuery : IQuery<IReadOnlyList<PriceListResponse>>;

internal sealed class GetPriceListsHandler(ICatalogDbContext db, ICurrentUser currentUser, TimeProvider time)
    : IQueryHandler<GetPriceListsQuery, IReadOnlyList<PriceListResponse>>
{
    public async Task<Result<IReadOnlyList<PriceListResponse>>> Handle(GetPriceListsQuery query, CancellationToken cancellationToken)
    {
        var lists = await db.PriceLists.AsNoTracking().OrderByDescending(l => l.IsDefault).ThenBy(l => l.Code).ToListAsync(cancellationToken);
        var lines = await (from l in db.PriceListLines.AsNoTracking()
                           join p in db.Products.AsNoTracking() on l.ProductId equals p.Id
                           select new { l.PriceListId, l.Price, p.StandardCost })
            .ToListAsync(cancellationToken);
        var today = Today.Of(time);
        var cost = currentUser.CanSeeCost();

        return lists.Select(list =>
        {
            var own = lines.Where(l => l.PriceListId == list.Id).ToList();
            var margins = cost ? own.Select(l => Margin.Of(l.Price, l.StandardCost)!.Value).ToList() : [];
            return new PriceListResponse(
                list.Id, list.Code, list.Name, list.Currency, list.ValidFrom, list.ValidTo, list.IsDefault, list.IsActive,
                list.IsValidOn(today), own.Count, margins.Count > 0 ? Math.Round(margins.Average(), 1) : null, list.SourceSystem, list.SyncedAtUtc);
        }).ToList();
    }
}
