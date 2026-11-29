using Microsoft.EntityFrameworkCore;
using SmartRep.Governance.Domain.Records;
using SmartRep.Governance.Infrastructure.Persistence;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Governance.Infrastructure.Services;

/// <summary>تخزين نتائج الطلبات بمفتاح عدم التكرار في القاعدة (NFR-12).</summary>
internal sealed class IdempotencyStore(GovernanceDbContext db, TimeProvider timeProvider) : IIdempotencyStore
{
    /// <summary>مدة كافية لتغطية أي إعادة إرسال بعد انقطاع الشبكة في الميدان.</summary>
    private static readonly TimeSpan Retention = TimeSpan.FromHours(48);

    public async Task<IdempotentResponse?> GetAsync(Guid userId, string key, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return await db.IdempotentRequests.AsNoTracking()
            .Where(r => r.UserId == userId && r.Key == key && r.ExpiresAtUtc > now)
            .Select(r => new IdempotentResponse(r.StatusCode, r.ResponseBody))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task SaveAsync(Guid userId, string key, string requestPath, IdempotentResponse response, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        db.IdempotentRequests.Add(new IdempotentRequest
        {
            Id = SequentialGuid.New(),
            UserId = userId,
            Key = key,
            RequestPath = requestPath,
            StatusCode = response.StatusCode,
            ResponseBody = response.Body,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.Add(Retention),
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // طلب مكرر وصل في نفس اللحظة وحُفظ قبلنا: الفهرس الفريد منع التكرار، ولا شيء آخر مطلوب
        }
    }

    /// <summary>حذف المفاتيح المنتهية. تستدعيه مهمة Hangfire مجدولة يومياً.</summary>
    public async Task<int> PurgeExpiredAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return await db.IdempotentRequests.Where(r => r.ExpiresAtUtc <= now).ExecuteDeleteAsync(cancellationToken);
    }
}
