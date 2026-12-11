using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Domain.Variances;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application.Variances;

/// <summary>
/// مهمة مجدولة (القرار 2): ما انقضت مهلة رده يُحال للاعتماد «لم يرد» ويُشعَر مدير المطلوب رده. عدم الرد لا يُعد موافقة.
/// </summary>
public sealed class VarianceStatementExpiry(IInventoryDbContext db, IStockWrites writes, VarianceNotices notices, TimeProvider time)
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var due = await db.Variances.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(v => v.Status == VarianceStatus.AwaitingStatement && v.StatementStatus == StatementStatus.Requested && v.StatementDueAtUtc <= now)
            .OrderBy(v => v.StatementDueAtUtc)
            .Select(v => v.Id)
            .Take(100)
            .ToListAsync(cancellationToken);

        // كل حالة في معاملتها: إفادة وصلت للحالة نفسها في اللحظة نفسها تتعارض معها وحدها، فتُعاد قراءتها فتجدها مُجابة،
        // ولا يتوقف إحالة الباقي
        var expired = 0;
        foreach (var id in due)
        {
            TransferVariance? done = null;
            var result = await writes.RunAsync(
                async () =>
                {
                    done = null;
                    var variance = await db.Variances.IgnoreQueryFilters([QueryFilters.DataScope]).Include(v => v.Lines)
                        .FirstOrDefaultAsync(v => v.Id == id, cancellationToken);
                    if (variance is not null && variance.ExpireStatement(now))
                    {
                        await db.SaveChangesAsync(cancellationToken);
                        done = variance;
                    }

                    return Result.Success();
                },
                cancellationToken);

            if (result.IsSuccess && done is not null)
            {
                expired++;
                await notices.NoResponseAsync(done, cancellationToken);
            }
        }

        return expired;
    }
}
