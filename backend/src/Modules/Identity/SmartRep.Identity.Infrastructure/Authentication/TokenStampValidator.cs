using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Infrastructure.Persistence;

namespace SmartRep.Identity.Infrastructure.Authentication;

/// <summary>
/// NFR-05: إبطال الجلسة فوراً عند تغيير دور المستخدم أو حالته.
///
/// مشكلة JWT: التوكن صالح حتى انتهاء مدته ولو أوقفنا المستخدم. الحل: مع كل طلب نقارن بصمة الأمان
/// داخل التوكن بالبصمة الحالية للمستخدم. أي تغيير أمني (إيقاف، تغيير صلاحيات، كلمة مرور) يغيّر البصمة،
/// فتُرفض كل التوكنات القديمة في الطلب التالي مباشرة.
/// البصمة تُخزَّن مؤقتاً لدقيقتين حتى لا نستعلم القاعدة مع كل طلب، ونُبطل التخزين فور أي تغيير.
/// </summary>
internal sealed class TokenStampValidator(HybridCache cache, IServiceScopeFactory scopeFactory) : ISecurityStampCache
{
    private static readonly HybridCacheEntryOptions CacheOptions = new() { Expiration = TimeSpan.FromMinutes(2) };

    public async Task<bool> IsValidAsync(Guid userId, string? tokenStamp, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(tokenStamp))
        {
            return false;
        }

        var current = await cache.GetOrCreateAsync(
            CacheKey(userId),
            async ct =>
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<SmartRepIdentityDbContext>();

                // المستخدم الموقوف يُعامل كبصمة فارغة، فتفشل المقارنة
                return await db.Users.AsNoTracking()
                    .Where(u => u.Id == userId && u.IsActive)
                    .Select(u => u.SecurityStamp)
                    .FirstOrDefaultAsync(ct) ?? string.Empty;
            },
            CacheOptions,
            cancellationToken: cancellationToken);

        return string.Equals(current, tokenStamp, StringComparison.Ordinal);
    }

    public Task InvalidateAsync(Guid userId, CancellationToken cancellationToken) =>
        cache.RemoveAsync(CacheKey(userId), cancellationToken).AsTask();

    private static string CacheKey(Guid userId) => $"sstamp:{userId}";
}
