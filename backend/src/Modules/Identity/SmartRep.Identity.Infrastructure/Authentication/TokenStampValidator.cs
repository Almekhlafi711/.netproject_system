using System.ComponentModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Infrastructure.Persistence;

namespace SmartRep.Identity.Infrastructure.Authentication;

/// <summary>
/// NFR-05: إبطال الجلسة فوراً عند تغيير دور المستخدم أو حالته، أو حظر جهازه.
///
/// مشكلة JWT: التوكن صالح حتى انتهاء مدته ولو أوقفنا المستخدم. الحل: مع كل طلب نقارن بصمة الأمان
/// داخل التوكن بالبصمة الحالية للمستخدم، ونتحقق أن جهاز التوكن غير محظور. أي تغيير أمني (إيقاف، تغيير صلاحيات،
/// كلمة مرور) يغيّر البصمة، فتُرفض كل التوكنات القديمة في الطلب التالي مباشرة؛ وحظر الجهاز يرفض توكنه وحده (F1.3).
/// الحالة تُخزَّن مؤقتاً لدقيقتين حتى لا نستعلم القاعدة مع كل طلب، ونُبطل التخزين فور أي تغيير.
/// </summary>
internal sealed class TokenStampValidator(HybridCache cache, IServiceScopeFactory scopeFactory) : ISecurityStampCache
{
    private static readonly HybridCacheEntryOptions CacheOptions = new() { Expiration = TimeSpan.FromMinutes(2) };

    public async Task<bool> IsValidAsync(Guid userId, string? tokenStamp, string? deviceId, CancellationToken cancellationToken)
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
                var stamp = await db.Users.AsNoTracking()
                    .Where(u => u.Id == userId && u.IsActive)
                    .Select(u => u.SecurityStamp)
                    .FirstOrDefaultAsync(ct) ?? string.Empty;
                var blocked = await db.UserDevices.AsNoTracking()
                    .Where(d => d.UserId == userId && d.IsBlocked)
                    .Select(d => d.DeviceId)
                    .ToArrayAsync(ct);
                return new SessionState(stamp, blocked);
            },
            CacheOptions,
            cancellationToken: cancellationToken);

        return string.Equals(current.Stamp, tokenStamp, StringComparison.Ordinal)
               && (deviceId is null || !current.BlockedDevices.Contains(deviceId, StringComparer.Ordinal));
    }

    public Task InvalidateAsync(Guid userId, CancellationToken cancellationToken) =>
        cache.RemoveAsync(CacheKey(userId), cancellationToken).AsTask();

    private static string CacheKey(Guid userId) => $"session:{userId}";

    /// <summary>ما يُفحص به كل طلب: البصمة الحالية (فارغة للموقوف) والأجهزة المحظورة. لا يُعدَّل بعد إنشائه.</summary>
    [ImmutableObject(true)]
    internal sealed record SessionState(string Stamp, string[] BlockedDevices);
}
