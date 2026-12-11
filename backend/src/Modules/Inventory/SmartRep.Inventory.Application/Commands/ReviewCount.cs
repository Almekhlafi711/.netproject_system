using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Application.Shared;
using SmartRep.Inventory.Domain;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

public sealed record ReviewCountCommand(Guid Id, bool Approve, string? Note) : ICommand;

/// <summary>اعتماد الجرد: كل فرق يصبح حركة تسوية مستقلة مرتبطة بمستند الجرد (BR-09).</summary>
internal sealed class ReviewCountHandler(
    IInventoryDbContext db, InventoryAccess access, StockPoster poster, IStockWrites writes, TimeProvider time) : ICommandHandler<ReviewCountCommand>
{
    /// <summary>الرصيد يُكتب في معاملة واحدة تُعاد كاملة عند تعارض متزامن على السطر نفسه (F5.4).</summary>
    public Task<Result> Handle(ReviewCountCommand command, CancellationToken cancellationToken) =>
        writes.RunAsync(() => HandleOnceAsync(command, cancellationToken), cancellationToken);

    private async Task<Result> HandleOnceAsync(ReviewCountCommand command, CancellationToken cancellationToken)
    {
        var count = await db.Counts.Include(c => c.Lines).FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (count is null)
        {
            return Result.Failure(InventoryErrors.CountNotFound);
        }

        var now = time.GetUtcNow().UtcDateTime;
        var result = count.Review(command.Approve, access.Me, command.Note, now);
        if (result.IsFailure)
        {
            return result;
        }

        if (command.Approve)
        {
            // نقطة التماس الوحيدة مع الجرد في F5.5: فرق استلام لم يُحسم على صنف في هذا الموقع (بانتظار التسوية أو إعادة العدّ)
            // كميته لم تدخل رصيده بعد، فإن وجدها العدّ زائدة واعتُمد الجرد ثم سُوّي الفرق أو أُعيد العدّ لأُثبتت الكمية مرتين.
            // يُرفض الاعتماد حتى يُحسم الفرق (القرار 5)
            var extra = count.Lines.Where(l => l.Difference > 0).Select(l => l.ProductId).ToList();
            var pending = await db.Transfers.IgnoreQueryFilters([SmartRep.Application.Abstractions.Data.QueryFilters.DataScope])
                .Where(t => t.ToLocationId == count.LocationId && (t.Status == TransferStatus.PendingVariance || t.Status == TransferStatus.Recount))
                .SelectMany(t => t.Lines)
                .Where(l => l.Received != l.Dispatched && extra.Contains(l.ProductId))
                .Select(l => l.ProductName)
                .FirstOrDefaultAsync(cancellationToken);
            if (pending is not null)
            {
                return Result.Failure(InventoryErrors.PendingTransferOverage(pending));
            }

            var location = await db.Locations.IgnoreQueryFilters().FirstAsync(l => l.Id == count.LocationId, cancellationToken);
            var doc = new DocumentRef("Count", count.Id, count.Number);
            foreach (var line in count.Lines.Where(l => l.Difference != 0))
            {
                // التسوية ترحّل الفرق المعتمد. وإن نقص الرصيد بعد الجرد حتى صار الفرق يجعله سالباً، تُرفض برصيد غير كافٍ
                // (F5.3: لا رصيد سالب أبداً)، فيُعاد الجرد على الرصيد الحالي
                var posted = await poster.PostAsync(location, line.Product, line.Difference, MovementType.Adjustment, doc, access.Me, now, cancellationToken);
                if (posted.IsFailure)
                {
                    return posted;
                }
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
